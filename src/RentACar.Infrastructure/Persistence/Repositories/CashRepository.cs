using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using RentACar.Application.Common;
using RentACar.Application.Customers;
using RentACar.Application.Finance;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;

using RentACar.Domain.Common;

namespace RentACar.Infrastructure.Persistence.Repositories;

/// <summary>
/// Nakit işlem + defter kalıcılığı. PostAsync: No tahsisi + belge + dengeli defter
/// kümesi + (kira) Tahsilat/Bakiye → TEK transaction. Dengelilik (Σ borç = Σ alacak,
/// base) burada da doğrulanır (yapısal invariant guard).
/// </summary>
public sealed class CashRepository(IDbContextFactory<AppDbContext> factory) : ICashRepository
{
    private readonly IDbContextFactory<AppDbContext> _factory = factory;

    public async Task<IReadOnlyList<CashTransaction>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.CashTransactions.AsNoTracking().OrderByDescending(t => t.Tarih).ToListAsync(ct);
    }

    /// <summary>
    /// FAZ-67 — süzgeçli nakit işlem listesi (canlı <c>nakit_islem_ara.aspx</c>).
    ///
    /// <para>Cari adı/özel kodu PII ÇÖZÜLMEDEN okunur: <c>DisplayName</c> girdileri (Unvan/Ad/Soyad)
    /// ve <c>OzelKod</c> düz-metin kolonlardır. Ad araması bellek-içi ve ORDINAL yapılır — SQL'e
    /// <c>lower()</c> olarak itmek karşılaştırmayı iki ayrı kültüre böler ve Türkçe I/İ çiftinde
    /// sessizce eşleşmez (rezervasyon tarafında öğrenilen ders).</para>
    /// </summary>
    public async Task<IReadOnlyList<NakitIslemSatirDto>> SearchTransactionsAsync(
        CashFilter? filter = null, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var f = filter ?? new CashFilter();
        var limit = Math.Clamp(f.EnFazla, 1, 5000);

        var q = db.CashTransactions.AsNoTracking();
        if (f.Tip is { } tip) q = q.Where(t => t.Tip == tip);
        if (f.Bas is { } b) q = q.Where(t => t.Tarih >= b);
        if (f.Bit is { } bt) q = q.Where(t => t.Tarih <= bt);
        if (f.Hesap is { } h) q = q.Where(t => t.KarsiHesap == h);
        if (f.HesapId is { } hid)
            q = hid == Guid.Empty ? q.Where(t => t.HesapId == null) : q.Where(t => t.HesapId == hid);
        if (!string.IsNullOrWhiteSpace(f.Kanal))
        {
            var k = f.Kanal.Trim();
            q = q.Where(t => t.Kanal == k);
        }

        var transactions = await q.OrderByDescending(t => t.Tarih).Take(limit).ToListAsync(ct);
        if (transactions.Count == 0) return [];

        var customerIds = transactions.Select(t => t.CariId).Distinct().ToList();
        var customers = (await db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Tip, c.Unvan, c.Ad, c.Soyad, c.OzelKod, c.AnonimAd }).ToListAsync(ct))
            .ToDictionary(c => c.Id, c => (
                Ad: new Customer { Tip = c.Tip, Unvan = c.Unvan, Ad = c.Ad, Soyad = c.Soyad }.DisplayName,
                Kod: c.OzelKod, Anonymous: c.AnonimAd));

        IEnumerable<NakitIslemSatirDto> rows = transactions.Select(t =>
        {
            var c = customers.TryGetValue(t.CariId, out var v) ? v : (Ad: "—", Kod: (string?)null, Anonymous: false);
            return new NakitIslemSatirDto(t, c.Ad, c.Kod);
        });

        if (!string.IsNullOrWhiteSpace(f.Ara))
        {
            var a = f.Ara.Trim();
            rows = rows.Where(x =>
                x.Islem.No.Contains(a, StringComparison.OrdinalIgnoreCase)
                // KVKK: an anonymized customer is found only by the visible label, never by the real name.
                || CustomerAnonymity.Name(x.CariAd, customers.TryGetValue(x.Islem.CariId, out var c) && c.Anonymous)
                    .Contains(a, StringComparison.OrdinalIgnoreCase)
                || (x.CariKod?.Contains(a, StringComparison.OrdinalIgnoreCase) ?? false)
                || (x.Islem.Aciklama?.Contains(a, StringComparison.OrdinalIgnoreCase) ?? false));
        }
        return [.. rows];
    }

    public async Task<CashTransaction?> FindAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.CashTransactions.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
    }

    public async Task<bool> HasReversalAsync(Guid originalId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.CashTransactions.AsNoTracking().AnyAsync(t => t.TersAlinanId == originalId, ct);
    }

    public async Task<bool> OperationKeyExistsAsync(Guid operationKey, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.CashTransactions.AsNoTracking().AnyAsync(t => t.IslemAnahtari == operationKey, ct);
    }

    public async Task<CashTransaction?> FindByOperationKeyAsync(Guid operationKey, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.CashTransactions.AsNoTracking().FirstOrDefaultAsync(t => t.IslemAnahtari == operationKey, ct);
    }

    /// <summary>F1.4 mükerrer mesajı — servis ön-kontrolü, kilit-içi kontrol ve kısıt yolu AYNI metni verir.</summary>
    internal const string DuplicateMessage = "Bu işlem zaten kaydedilmiş (çift gönderim / mükerrer).";

    /// <summary>
    /// Kira tahsilat deltası — KİRA DÖVİZİNDE (K2 fix). Yön = Tip(Tahsilat:+/Ödeme:−) × TersKayitMi(−).
    /// TRY kira → TL-baz (AmountInBase, mevcut davranış). FX kira → tahsilat AYNI dövizde zorunlu (ham Amount);
    /// farklı döviz karışık-birim Bakiye üretirdi (1000 EUR kira + TL-baz delta → −34.000 "alacak") → red.
    /// </summary>
    /// <summary>
    /// Bir kasa hareketinin kira Tahsilat alanına etkisi. FAZ-68: mutabakat raporu da BU metodu
    /// çağırır — işaret/döviz kuralının ikinci bir kopyası çıkmasın (kopya çıksaydı rapor ile
    /// sözleşme satırı sessizce ayrışabilirdi).
    /// </summary>
    internal static decimal RentalDelta(CashTransaction tx, string? rentalCurrency)
    {
        var yon = (tx.Tip == CashTransactionType.Tahsilat ? 1m : -1m) * (tx.TersKayitMi ? -1m : 1m);
        var rental = RentACar.Application.ExchangeRates.ExchangeRateService.NormalizeCode(rentalCurrency);
        if (rental == "TRY") return yon * tx.Amount.AmountInBase;
        if (RentACar.Application.ExchangeRates.ExchangeRateService.NormalizeCode(tx.Amount.Currency) != rental)
            throw new ValidationException($"Kira dövizi {rental}; tahsilat/iade aynı dövizde girilmelidir.");
        return yon * tx.Amount.Amount;
    }

    /// <summary>Kira Tahsilat/Bakiye'yi ATOMİK SQL ile günceller (O1 fix: eşzamanlı tahsilatta kayıp yok;
    /// SET sağ tarafı ESKİ satır değerini okur → += yarışsız). Aynı transaction içinde çağrılır; RLS geçerli.</summary>
    // FAZ 4.2-B4: DonemFaturaUretici (job) kira Tahsilat/Bakiye deltasını da BU metottan uygular (tek kopya).
    internal static async Task ApplyRentalDeltaAsync(AppDbContext db, CashTransaction tx, CancellationToken ct)
    {
        if (tx.RentalId is not Guid rentalId) return;
        var rental = await db.Rentals.AsNoTracking()
            .Where(r => r.Id == rentalId).Select(r => new { r.Doviz }).FirstOrDefaultAsync(ct);
        if (rental is null) return;
        var delta = RentalDelta(tx, rental.Doviz);
        // F4.1 adversarial N3: İPTAL edilmiş kiraya TAHSİLAT yazılamaz — koşul UPDATE'in kendisinde: PG READ
        // COMMITTED'da UPDATE satır kilidini bekledikten sonra WHERE'i GÜNCEL satırda yeniden değerlendirir, yani
        // eşzamanlı iptal (aynı satır kilidi) commit ettiyse 0 satır → red, tüm hareket geri alınır. İade ÖDEMESİ ve
        // ters kayıtlar iptal kiraya bağlanabilir kalır (alınmış paranın iadesi — F4.4a sözleşmesi).
        var newCollection = tx.Tip == CashTransactionType.Tahsilat && !tx.TersKayitMi;
        var cancel = (int)RentalStatus.Iptal;
        var affected = await db.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE ""Rentals"" SET
                ""Tahsilat"" = ""Tahsilat"" + {delta},
                ""Bakiye"" = ""GenelToplam"" - (""Tahsilat"" + {delta}),
                ""UpdatedAtUtc"" = {DateTimeOffset.UtcNow}
            WHERE ""Id"" = {rentalId} AND (NOT {newCollection} OR ""Durum"" <> {cancel})", ct);
        if (affected == 0 && newCollection)
            throw new ValidationException("İptal edilmiş kiraya tahsilat yazılamaz.");
    }

    public async Task PostAsync(
        CashTransaction tx, IReadOnlyList<AccountLedgerEntry> entries, CancellationToken ct = default)
    {
        // Dengelilik guard: Σ Borç(base) == Σ Alacak(base).
        var debit = entries.Where(e => e.Direction == LedgerDirection.Debit).Sum(e => e.Amount.AmountInBase);
        var credit = entries.Where(e => e.Direction == LedgerDirection.Credit).Sum(e => e.Amount.AmountInBase);
        if (debit != credit)
            throw new ValidationException($"Defter dengesiz: borç {debit} ≠ alacak {credit}.");

        await PgRetry.RunAsync(async () => // P0-5: deadlock/serialization çakışmasında baştan dene
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            await using var dbTx = await db.Database.BeginTransactionAsync(ct);

            tx.No = await DocumentNoGenerator.GenerateAsync(db, db.TenantId,
                tx.Tip == CashTransactionType.Odeme ? DocumentNoType.Tediye : DocumentNoType.Tahsilat, ct);
            db.CashTransactions.Add(tx);
            db.AccountLedgerEntries.AddRange(entries);
            await ApplyRentalDeltaAsync(db, tx, ct); // atomik SQL += (O1); kira dövizi doğrulanır (K2)

            try
            {
                await db.SaveChangesAsync(ct);
                await dbTx.CommitAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Kısmi unique index çakışması: ya aynı işlemin ikinci ters kaydı ya da aynı IslemAnahtari ile
                // çift-submit (adversarial M5) → her iki halde idempotent reddet.
                await dbTx.RollbackAsync(ct);
                RentACar.Application.Observability.RacarMetrics.LedgerIdempotentRejected(); // metrik: idempotent red
                // F1.4: ters kayıt yarışında mesaj servis ön-kontrolüyle BİREBİR aynı (tip de aynı: Mukerrer)
                // → sonuç sıralı/eşzamanlı ayrımına bağlı değil.
                var secondReverse = (ex.InnerException as PostgresException)?.ConstraintName == IdempotencyConstraint.SecondReversal;
                throw IdempotencyConstraint.Red(ex, secondReverse
                    ? "Bu işlem zaten ters kaydedilmiş."
                    : DuplicateMessage);
            }
        }, ct);
    }

    public async Task<Dictionary<Guid, Guid>> InvoiceRentalsAsync(
        IReadOnlyCollection<Guid> invoiceIds, CancellationToken ct = default)
    {
        if (invoiceIds.Count == 0) return [];
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.Invoices.AsNoTracking()
            .Where(i => invoiceIds.Contains(i.Id) && i.RentalId != null)
            .Select(i => new { i.Id, RentalId = i.RentalId!.Value })
            .ToDictionaryAsync(x => x.Id, x => x.RentalId, ct);
    }

    public async Task<Dictionary<Guid, decimal>> GetAllocationTotalsAsync(
        IReadOnlyCollection<Guid> ledgerEntryIds, CancellationToken ct = default)
    {
        if (ledgerEntryIds.Count == 0) return [];
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.KapatmaTahsisleri.AsNoTracking()
            .Where(t => ledgerEntryIds.Contains(t.LedgerEntryId))
            .GroupBy(t => t.LedgerEntryId)
            .Select(g => new { g.Key, Toplam = g.Sum(x => x.KapatilanBaz) })
            .ToDictionaryAsync(x => x.Key, x => x.Toplam, ct);
    }

    public async Task PostAccountClosingAsync(
        Guid customerId, CashTransaction tx, IReadOnlyList<AccountLedgerEntry> entries,
        IReadOnlyList<KapatmaTahsis> allocations, CancellationToken ct = default)
    {
        // Dengelilik guard (PostAsync deseni).
        var debit = entries.Where(e => e.Direction == LedgerDirection.Debit).Sum(e => e.Amount.AmountInBase);
        var credit = entries.Where(e => e.Direction == LedgerDirection.Credit).Sum(e => e.Amount.AmountInBase);
        if (debit != credit)
            throw new ValidationException($"Defter dengesiz: borç {debit} ≠ alacak {credit}.");
        if (allocations.Count == 0)
            throw new ValidationException("Kapatma en az bir tahsis içermelidir.");

        await PgRetry.RunAsync(async () =>
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            await using var dbTx = await db.Database.BeginTransactionAsync(ct);

            // TOCTOU çiti (adversarial H2): (tenant, cari) danışma kilidi — bu carinin kapatma
            // işlemleri tx sonuna dek SIRALANIR. Kontroller kilidin ARKASINDA yapılır; kilitsiz
            // sürümde 8 eşzamanlı kapatma çiti geçip bakiyeyi −7000'e düşürmüştü.
            await SettlementLockAsync(db, customerId, ct);

            // F1.4 — ANAHTAR ÖNCE: aynı anahtarlı ikinci gönderim, tahsis/bakiye çitlerinden ÖNCE mükerrer
            // sayılır. Aksi halde ilk gönderim kalemi TAMAMEN kapattıysa ikinci "zaten kapatılmış" (400),
            // kısmen kapattıysa kısıt (409) alıyordu — sonuç tutara bağlıydı.
            if (tx.IslemAnahtari is Guid key &&
                await db.CashTransactions.AsNoTracking().AnyAsync(t => t.IslemAnahtari == key, ct))
                throw new DuplicateOperationException(DuplicateMessage);

            // 1) TAHSİS ÇİTİ (asıl çit): bir borç satırına tahsis edilen toplam, o satırın baz
            //    tutarını AŞAMAZ. Aynı kalemi ikinci kez kapatmayı engelleyen budur — bakiye çiti
            //    tek başına yetmiyordu (adversarial H1).
            var targetIds = allocations.Select(t => t.LedgerEntryId).Distinct().ToList();
            var rows = await db.AccountLedgerEntries.AsNoTracking()
                .Where(e => targetIds.Contains(e.Id))
                .Select(e => new { e.Id, e.AccountType, e.AccountRef, e.Direction,
                                   A = e.Amount.Amount, R = e.Amount.Rate })
                .ToListAsync(ct);
            var existing = await db.KapatmaTahsisleri.AsNoTracking()
                .Where(t => targetIds.Contains(t.LedgerEntryId))
                .GroupBy(t => t.LedgerEntryId)
                .Select(g => new { g.Key, Toplam = g.Sum(x => x.KapatilanBaz) })
                .ToDictionaryAsync(x => x.Key, x => x.Toplam, ct);

            foreach (var group in allocations.GroupBy(t => t.LedgerEntryId))
            {
                var row = rows.FirstOrDefault(s => s.Id == group.Key)
                    ?? throw new ValidationException("Kapatılacak kalem bulunamadı.");
                if (row.AccountType != LedgerAccountType.Cari || row.AccountRef != customerId)
                    throw new ValidationException("Kapatılacak kalem bu cariye ait değil.");
                if (row.Direction != LedgerDirection.Debit)
                    throw new ValidationException("Yalnız BORÇ kalemleri kapatılabilir.");

                var rowBase = row.A * row.R;
                var previousItems = existing.TryGetValue(group.Key, out var t0) ? t0 : 0m;
                var newItem = group.Sum(x => x.KapatilanBaz);
                // Kuruş toleransı: satır bazı 4-6 haneli kurla türetilir, tahsis kuruşa yuvarlanır.
                if (previousItems + newItem > rowBase + 0.005m)
                    throw new ValidationException(
                        $"Kalem zaten kapatılmış ya da tutar kalemi aşıyor (kalem {rowBase:N2}, önceki {previousItems:N2}, istenen {newItem:N2}).");
            }

            // 2) BAKİYE ÇİTİ (ikincil): yuvarlanmamış karşılaştırma (adversarial M3 — iki tarafı
            //    ayrı ayrı yukarı yuvarlamak bakiyeyi 0,0044 aşırıyordu).
            var accountLines = await db.AccountLedgerEntries.AsNoTracking()
                .Where(e => e.AccountType == LedgerAccountType.Cari && e.AccountRef == customerId)
                .Select(e => new { e.Direction, A = e.Amount.Amount, R = e.Amount.Rate })
                .ToListAsync(ct);
            var balance = accountLines.Sum(r => r.Direction == LedgerDirection.Debit ? r.A * r.R : -(r.A * r.R));
            var collectAmount = tx.Amount.AmountInBase;
            if (balance <= 0m)
                throw new ValidationException("Carinin kapatılacak borcu yok (bakiye borçlu değil).");
            if (collectAmount > balance)
                throw new ValidationException(
                    $"Tahsil edilecek tutar ({collectAmount:N2}) carinin güncel borcunu ({balance:N2}) aşıyor.");

            tx.No = await DocumentNoGenerator.GenerateAsync(db, db.TenantId, DocumentNoType.Tahsilat, ct);
            db.CashTransactions.Add(tx);
            db.AccountLedgerEntries.AddRange(entries);
            db.KapatmaTahsisleri.AddRange(allocations);
            await ApplyRentalDeltaAsync(db, tx, ct);   // kira bağlıysa Tahsilat/Bakiye atomik güncellenir

            try
            {
                await db.SaveChangesAsync(ct);
                await dbTx.CommitAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                await dbTx.RollbackAsync(ct);
                RentACar.Application.Observability.RacarMetrics.LedgerIdempotentRejected();
                throw IdempotencyConstraint.Red(ex, DuplicateMessage);
            }
        }, ct);
    }

    /// <summary>Kapatma serileştirme kilidi — depozito desenıyle aynı (pg_advisory_xact_lock).</summary>
    private static async Task SettlementLockAsync(AppDbContext db, Guid customerId, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        cmd.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(@k, 42))";
        var p = cmd.CreateParameter();
        p.ParameterName = "k";
        p.Value = $"kapatma:{db.TenantId}:{customerId}";
        cmd.Parameters.Add(p);
        await cmd.ExecuteScalarAsync(ct);
    }

    public async Task PostDepositTransactionAsync(
        Guid customerId, bool shouldCheck, DepozitoIrat? auditTrail,
        IReadOnlyList<AccountLedgerEntry> entries, bool rateGiven, CancellationToken ct = default)
    {
        // Dengelilik guard (PostAsync deseni).
        var debit = entries.Where(e => e.Direction == LedgerDirection.Debit).Sum(e => e.Amount.AmountInBase);
        var credit = entries.Where(e => e.Direction == LedgerDirection.Credit).Sum(e => e.Amount.AmountInBase);
        if (debit != credit)
            throw new ValidationException($"Defter dengesiz: borç {debit} ≠ alacak {credit}.");
        var requested = entries[0].Amount;
        void SetRate(decimal rate)
        {
            foreach (var e in entries) e.Amount = e.Amount with { Rate = rate };
            if (auditTrail is not null) auditTrail.Kur = rate;
        }

        await PgRetry.RunAsync(async () =>
        {
            SetRate(requested.Rate); // a retry must not keep the rate of the failed attempt
            await using var db = await _factory.CreateDbContextAsync(ct);
            await using var dbTx = await db.Database.BeginTransactionAsync(ct);

            // TOCTOU çiti (adversarial 1.2 Medium): (tenant, cari) danışma kilidi — bu carinin depozito
            // işlemleri tx sonuna dek sıralanır; bakiye kontrolü kilidin ARKASINDA yapılır → eşzamanlı
            // iki iade/irat toplamı tutulanı aşamaz.
            // #299 L2: anahtar kilidi cari kilidinden ÖNCE (sabit sıra → kilitlenme yok). Farklı carili al/iade
            // gibi farklı TÜRDEKİ iki gönderim aynı anahtarla yarışırsa unique index (SourceType dahil) ikisini de
            // kabul ederdi; anahtar kilidi ikinciyi birincinin kaydını görmeye zorlar.
            await AdvisoryLockAsync(db, $"depozito-anahtar:{db.TenantId}:{entries[0].SourceId}", ct);
            await DepositLockAsync(db, customerId, ct);

            // F1.4 — ANAHTAR ÖNCE (kilidin arkasında): bu (SourceType, SourceId) kümesi bu kiracıda zaten
            // yazılmışsa çift gönderimdir → I3 sözleşmesiyle AYNI sessiz idempotent no-op. Bakiye çitinden
            // ÖNCE bakılır; yoksa tutulanın TAMAMINI iade eden bir gönderimin tekrarı "tutulanı aşamaz"
            // (400) alıyor, kısmi iadenin tekrarı sessiz geçiyordu — sonuç tutara bağlıydı. Anahtarsız
            // çağrıda SourceId taze Guid'dir, bu sorgu hiçbir şey bulmaz.
            // Adversarial MEDIUM-1: sessiz başarı YALNIZ içerik birebir aynıysa (cari, hesap, tutar, döviz,
            // kur; irat'ta ayrıca kira atfı). Aynı anahtar başka cari/tutarla → 409 (önceden sessizce hiçbir
            // şey yazmadan "tamam" dönüyordu).
            // Without a typed rate a resend is compared at the saved rate (the daily rate may have changed meanwhile).
            if (!rateGiven)
            {
                var (sourceType, sourceId) = (entries[0].SourceType, entries[0].SourceId);
                var savedRate = await db.AccountLedgerEntries.AsNoTracking()
                    .Where(e => e.SourceType == sourceType && e.SourceId == sourceId)
                    .Select(e => (decimal?)e.Amount.Rate).FirstOrDefaultAsync(ct);
                if (savedRate is { } saved) SetRate(saved);
            }
            if (await DepositExistsAsync(db, entries, auditTrail, ct))
            {
                await dbTx.RollbackAsync(ct);
                return;
            }

            if (shouldCheck)
            {
                var rows = await db.AccountLedgerEntries.AsNoTracking()
                    .Where(e => e.AccountType == LedgerAccountType.Depozito && e.AccountRef == customerId)
                    .ToListAsync(ct);
                var kept = -rows.Sum(e => e.SignedBase);
                var (heldAmount, bookedRate) = requested.Currency == "TRY" ? (0m, 0m) : DepositHoldings.Held(rows, requested.Currency);
                // Nothing held in this currency (e.g. refunding a EUR deposit in TRY): only the TRY-value check below applies.
                if (heldAmount > 0m)
                {
                    if (requested.Amount > heldAmount)
                        throw new ValidationException(
                            $"İşlem tutarı ({requested.Amount:0.####} {requested.Currency}) tutulan depozitoyu ({heldAmount:0.####} {requested.Currency}) aşamaz.", "tutar");
                    if (rateGiven && decimal.Round(requested.Rate, 6) != bookedRate)
                        throw new ValidationException(
                            $"Bu depozito {bookedRate:0.######} kurundan tutuluyor; iade, mahsup ve irat aynı kurdan yazılır. Kur alanını boş bırakın.", "kur");
                    SetRate(bookedRate);
                }
                if (decimal.Round(entries[0].Amount.Rate, 6) <= 0m) // no daily rate and nothing held in this currency, or a typed rate the column stores as 0
                    throw new ValidationException(rateGiven
                        ? "Kur en az 0,000001 olmalıdır."
                        : $"{requested.Currency} için kur bulunamadı; kur alanını doldurun.", "kur");
                var outflow = entries
                    .Where(e => e.AccountType == LedgerAccountType.Depozito && e.Direction == LedgerDirection.Debit)
                    .Sum(e => e.Amount.AmountInBase);
                // One cent of tolerance: the balance shown on the screen is rounded and must be refundable. The first check keeps
                // an outflow worth less than a cent (thousands of dollars at a typed rate of 0.000001) from passing with nothing held.
                if (RoundToCents(kept) <= 0m || outflow > kept + 0.01m)
                    throw new ValidationException($"İşlem tutarı ({outflow:0.##} TL) tutulan depozitoyu ({kept:0.##} TL) aşamaz.", "tutar");
            }

            if (auditTrail is not null)
            {
                // Kira bağı çiti: verilen kira BU carinin olmalı (yanlış araca gelir atfı engellenir).
                if (auditTrail.RentalId is { } rid)
                {
                    var customer = await db.Rentals.Where(r => r.Id == rid)
                        .Select(r => (Guid?)r.MusteriId).FirstOrDefaultAsync(ct)
                        ?? throw new ValidationException("İrat için verilen kira bulunamadı.");
                    if (customer != auditTrail.CariId)
                        throw new ValidationException("İrat kirası bu cariye ait değil.");
                }
                db.DepozitoIratlar.Add(auditTrail);
            }
            db.AccountLedgerEntries.AddRange(entries);
            try
            {
                await db.SaveChangesAsync(ct);
                await dbTx.CommitAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                await dbTx.RollbackAsync(ct);
                // TENANT-GÖRÜNÜR teyit (adversarial 1.2 Low): aynı kayıt bu tenant'ta varsa gerçek
                // çift-submit → sessiz idempotent no-op (I3). Görünmüyorsa (çapraz-tenant PK çakışması)
                // sessiz yutmak geliri kaybettirir → net red. F1.4 MEDIUM-1: görünse de içerik farklıysa
                // (farklı cari kilitleri aynı anahtarla yarıştı) → 409 (DepozitoMevcutMuAsync fırlatır).
                if (!await DepositExistsAsync(db, entries, auditTrail, ct))
                    throw new ValidationException("İşlem anahtarı başka bir kayıtla çakıştı — yeni anahtarla tekrar deneyin.");
            }
        }, ct);
    }

    /// <summary>
    /// F1.4 — bu (SourceType, SourceId) kümesi bu kiracıda yazılmış mı? Yazılmamışsa false. Yazılmış ve
    /// içerik gelenle BİREBİR aynıysa true (çağıran sessiz no-op yapar). Yazılmış ama içerik farklıysa
    /// (başka cari/hesap/tutar ya da irat'ta başka kira) <see cref="DuplicateOperationException"/>.
    /// </summary>
    private static async Task<bool> DepositExistsAsync(
        AppDbContext db, IReadOnlyList<AccountLedgerEntry> entries, DepozitoIrat? auditTrail, CancellationToken ct)
    {
        // #299 L2: anahtar TÜM depozito türlerinde tekildir. Aynı anahtarla BAŞKA türde (al ↔ iade/mahsup/irat)
        // yazılmış küme varsa bu farklı bir işlemdir → 409 mukerrer + mevcut (ayniIcerik=false). Önceden unique
        // index SourceType'ı da içerdiği için iade, al'ın anahtarıyla 200 ve AYNI id dönüp ikinci kez yazılıyordu.
        var sourceId = entries[0].SourceId;
        var sourceType = entries[0].SourceType;
        var otherType = await db.AccountLedgerEntries.AsNoTracking()
            .Where(e => e.SourceId == sourceId && e.SourceType != sourceType
                        && EF.Functions.Like(e.SourceType, "Depozito%") && e.AccountType == LedgerAccountType.Depozito)
            .Select(e => new { e.SourceType, e.Amount.Amount, e.Amount.Currency })
            .FirstOrDefaultAsync(ct);
        if (otherType is not null)
            throw new DuplicateOperationException(DuplicateOperationException.DifferentContentMessage,
                new MevcutIslem(sourceId, DepositLabel(otherType.SourceType), otherType.Amount, otherType.Currency, AyniIcerik: false));

        var existing = await LedgerSet.ReadAsync(db, [sourceType], [sourceId], ct);
        if (existing.Count == 0) return false;
        if (!LedgerSet.Same(existing, entries)) throw DuplicateOperationException.DifferentContent();
        if (auditTrail is not null)
        {
            var savedRental = await db.DepozitoIratlar.AsNoTracking()
                .Where(d => d.Id == auditTrail.Id).Select(d => d.RentalId).FirstOrDefaultAsync(ct);
            if (savedRental != auditTrail.RentalId) throw DuplicateOperationException.DifferentContent();
        }
        return true;
    }

    /// <summary>409 <c>mevcut.belgeNo</c> yerine gösterilen işlem türü (depozito işlemlerinin belge numarası yok).</summary>
    private static string DepositLabel(string sourceType) => sourceType switch
    {
        "DepozitoAl" => "Depozito al",
        "DepozitoIade" => "Depozito iade",
        "DepozitoMahsup" => "Depozito mahsup",
        "DepozitoIrat" => "Depozito irat",
        _ => sourceType,
    };

    /// <summary>Transaction-scoped pg_advisory_xact_lock on an arbitrary key (released at commit/rollback).</summary>
    private static async Task AdvisoryLockAsync(AppDbContext db, string key, CancellationToken ct)
    {
        var conn = db.Database.GetDbConnection();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        cmd.CommandText = "SELECT pg_advisory_xact_lock(hashtextextended(@k, 42))";
        var p = cmd.CreateParameter();
        p.ParameterName = "k";
        p.Value = key;
        cmd.Parameters.Add(p);
        await cmd.ExecuteScalarAsync(ct);
    }

    /// <summary>(tenant, cari) kapsamlı pg_advisory_xact_lock — tx bitince otomatik bırakılır.</summary>
    private static Task DepositLockAsync(AppDbContext db, Guid customerId, CancellationToken ct)
        => AdvisoryLockAsync(db, $"depozito:{db.TenantId}:{customerId}", ct);

    public async Task PostBatchAsync(IReadOnlyList<CashPosting> items, CancellationToken ct = default)
    {
        if (items.Count == 0) throw new ValidationException("Toplu işlem en az bir satır içermelidir.");

        // Her satır dengeli olmalı (yapısal invariant).
        foreach (var it in items)
        {
            var d = it.Entries.Where(e => e.Direction == LedgerDirection.Debit).Sum(e => e.Amount.AmountInBase);
            var c = it.Entries.Where(e => e.Direction == LedgerDirection.Credit).Sum(e => e.Amount.AmountInBase);
            if (d != c) throw new ValidationException($"Defter dengesiz: borç {d} ≠ alacak {c}.");
        }

        await PgRetry.RunAsync(async () => // P0-5: deadlock/serialization çakışmasında baştan dene
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            await using var dbTx = await db.Database.BeginTransactionAsync(ct);

            // ATOMİK: tüm satırlar TEK transaction'da. No'lar boşluksuz; rollback olursa sıra geri alınır.
            foreach (var it in items)
            {
                it.Tx.No = await DocumentNoGenerator.GenerateAsync(db, db.TenantId,
                    it.Tx.Tip == CashTransactionType.Odeme ? DocumentNoType.Tediye : DocumentNoType.Tahsilat, ct);
                db.CashTransactions.Add(it.Tx);
                db.AccountLedgerEntries.AddRange(it.Entries);
                await ApplyRentalDeltaAsync(db, it.Tx, ct); // atomik += (O1) + kira dövizi doğrulama (K2)
            }

            try
            {
                await db.SaveChangesAsync(ct);
                await dbTx.CommitAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // İşlem anahtarı çakışması (aynı toplu işlem yeniden gönderildi) → TÜM batch geri alınır (idempotent).
                await dbTx.RollbackAsync(ct);
                throw IdempotencyConstraint.Red(ex, "Bu toplu işlem zaten kaydedilmiş.");
            }
        }, ct);
    }

    public async Task<decimal> GetAccountBalanceAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        // Σ (Borç +AmountInBase, Alacak −AmountInBase). AmountInBase = Amount * Rate.
        var rows = await db.AccountLedgerEntries.AsNoTracking()
            .Where(e => e.AccountType == LedgerAccountType.Cari && e.AccountRef == customerId)
            .Select(e => new { e.Direction, e.Amount })
            .ToListAsync(ct);
        return rows.Sum(r => r.Direction == LedgerDirection.Debit ? r.Amount.AmountInBase : -r.Amount.AmountInBase);
    }

    public async Task<decimal> GetDepositBalanceAsync(Guid customerId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        // Depozito yükümlülük: Alacak (al) +AmountInBase, Borç (iade/mahsup) −AmountInBase → elde tutulan.
        var rows = await db.AccountLedgerEntries.AsNoTracking()
            .Where(e => e.AccountType == LedgerAccountType.Depozito && e.AccountRef == customerId)
            .Select(e => new { e.Direction, e.Amount })
            .ToListAsync(ct);
        return RoundToCents(rows.Sum(r => r.Direction == LedgerDirection.Credit ? r.Amount.AmountInBase : -r.Amount.AmountInBase));
    }

    /// <summary>Hides the sub-cent remainder left by rounding the average rate to 6 decimals.</summary>
    private static decimal RoundToCents(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    public async Task<Dictionary<Guid, decimal>> GetDepositBalancesAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        // GetDepozitoBakiyeAsync ile AYNI kural (Alacak +, Borç −, AmountInBase), cari başına tek geçişte.
        var rows = await db.AccountLedgerEntries.AsNoTracking()
            .Where(e => e.AccountType == LedgerAccountType.Depozito && e.AccountRef != null)
            .Select(e => new { e.AccountRef, e.Direction, e.Amount })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.AccountRef!.Value)
            .Select(g => (g.Key, Bakiye: RoundToCents(g.Sum(r => r.Direction == LedgerDirection.Credit ? r.Amount.AmountInBase : -r.Amount.AmountInBase))))
            .Where(x => x.Bakiye != 0m)
            .ToDictionary(x => x.Key, x => x.Bakiye);
    }

    /// <summary>
    /// FAZ-59 — cari virman geçmişi. Künye tablosu sürücüdür; TUTAR defterin DEBIT bacağından
    /// okunur (künye para taşımaz → listedeki rakam ile carinin ekstresi ayrışamaz).
    ///
    /// <para>Künyesi olmayan ESKİ virmanlar (bu faz öncesi yazılmış defter satırları) listede
    /// GÖRÜNMEZ — künye tablosu o kayıtlar için hiç doldurulmadı. Bunları geriye dönük üretmek
    /// vade/makbuz/şube alanlarını UYDURMAK olurdu; boş künyeyle listelemek de "bilgi girilmemiş"
    /// ile "kayıt eski" ayrımını kaybettirirdi. Ekranda bu durum açıkça yazılıdır.</para>
    /// </summary>
    /// <summary>
    /// FAZ-50 adversarial M7 — künye SALT-YAZILIR kalmasın: kullanıcı formda doldurduğu Makbuz No
    /// ve İşlem Şubesi'ni bir daha göremiyordu. Tutar DEFTERDEN (Debit bacağı) okunur; künye
    /// para taşımaz (tek kaynak kuralı).
    /// </summary>
    /// <summary>
    /// FAZ-50 adversarial M7 + FAZ-58 — kasa/banka virman geçmişi.
    ///
    /// <para><b>DEFTER ÖNCELİKLİ (FAZ-58 düzeltmesi):</b> sorgu künye tablosundan DEĞİL
    /// <c>AccountLedgerEntry</c>'den başlar. Künyeden başlayan ilk sürüm, künye tablosu FAZ-50'de
    /// açıldığı için <b>ondan önceki bütün virmanları sessizce gizliyordu</b>. Defter otoritedir;
    /// künye (makbuz no / şube / işlemi yapan) varsa eklenir, yoksa satır künyesiz görünür.</para>
    ///
    /// <para>Tutar Debit (hedef) bacağından okunur — künye para taşımaz.</para>
    /// </summary>
    public async Task<IReadOnlyList<CashTransferRowDto>> ListCashTransfersAsync(
        CashTransferFilter? filter = null, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var f = filter ?? new CashTransferFilter();
        var limit = Math.Clamp(f.EnFazla, 1, 2000);

        var q = db.AccountLedgerEntries.AsNoTracking().Where(e => e.SourceType == "Virman");
        if (f.Bas is { } b) q = q.Where(e => e.EntryDateUtc >= b);
        if (f.Bit is { } t) q = q.Where(e => e.EntryDateUtc <= t);

        var legs = await q
            .Select(e => new
            {
                e.SourceId, e.EntryDateUtc, e.AccountType, e.AccountRef, e.Direction,
                Tutar = e.Amount.Amount, e.Amount.Currency, e.Amount.Rate, e.Description
            })
            .ToListAsync(ct);
        if (legs.Count == 0) return [];

        // Hesap süzgeci: kaynak VEYA hedef tarafı o hesap olan virmanlar.
        var groups = legs.GroupBy(x => x.SourceId).ToList();
        if (f.HesapId is { } hid)
            groups = [.. groups.Where(g => g.Any(x => x.AccountRef == hid))];

        var ids = groups.Select(g => g.Key).ToList();
        var profiles = (await db.KasaVirmanBilgileri.AsNoTracking()
            .Where(k => ids.Contains(k.Id)).ToListAsync(ct)).ToDictionary(k => k.Id);

        var rows = new List<CashTransferRowDto>(groups.Count);
        foreach (var g in groups)
        {
            // Dengeli çift: Debit = hedef (para giren), Credit = kaynak (para çıkan).
            var target = g.FirstOrDefault(x => x.Direction == LedgerDirection.Debit);
            var source = g.FirstOrDefault(x => x.Direction == LedgerDirection.Credit);
            if (target is null || source is null) continue;   // yarım küme olamaz (LedgerPoster dengeyi zorlar)

            profiles.TryGetValue(g.Key, out var k);
            rows.Add(new CashTransferRowDto(
                g.Key, k?.Tarih ?? target.EntryDateUtc,
                source.AccountType, target.AccountType,
                source.AccountRef, target.AccountRef,
                target.Tutar, target.Currency, target.Rate,
                k?.MakbuzNo, k?.Sube, k?.IslemYapan, k?.Aciklama ?? target.Description,
                KunyeVar: k is not null));
        }

        if (!string.IsNullOrWhiteSpace(f.Ara))
        {
            var a = f.Ara.Trim();
            rows = [.. rows.Where(x =>
                (x.MakbuzNo?.Contains(a, StringComparison.OrdinalIgnoreCase) ?? false)
                || (x.Sube?.Contains(a, StringComparison.OrdinalIgnoreCase) ?? false)
                || (x.Aciklama?.Contains(a, StringComparison.OrdinalIgnoreCase) ?? false))];
        }

        return [.. rows.OrderByDescending(x => x.Tarih).ThenBy(x => x.Id).Take(limit)];
    }

    public async Task<IReadOnlyList<CustomerTransferRowDto>> ListAccountTransfersAsync(
        CustomerTransferFilter? filter = null, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        var q = db.CariVirmanBilgileri.AsNoTracking();
        if (filter is not null)
        {
            if (filter.CariId is { } c) q = q.Where(x => x.KaynakCariId == c || x.HedefCariId == c);
            if (filter.Bas is { } b) q = q.Where(x => x.Tarih >= b);
            if (filter.Bit is { } t) q = q.Where(x => x.Tarih <= t);
            if (!string.IsNullOrWhiteSpace(filter.Ara))
            {
                var a = filter.Ara.Trim();
                q = q.Where(x => (x.MakbuzNo != null && EF.Functions.ILike(x.MakbuzNo, $"%{a}%"))
                              || (x.Aciklama != null && EF.Functions.ILike(x.Aciklama, $"%{a}%"))
                              || (x.Sube != null && EF.Functions.ILike(x.Sube, $"%{a}%")));
            }
        }

        var limit = Math.Clamp(filter?.EnFazla ?? 1000, 1, 10000);
        var profiles = await q.OrderByDescending(x => x.Tarih).Take(limit).ToListAsync(ct);
        if (profiles.Count == 0) return [];

        var ids = profiles.Select(k => k.Id).ToList();
        // Tutar DEFTERDEN: virmanın Debit bacağı (hedef cariye giren tutar) işlemin tutarıdır.
        var amounts = await db.AccountLedgerEntries.AsNoTracking()
            .Where(e => e.SourceType == "CariVirman" && e.Direction == LedgerDirection.Debit
                        && ids.Contains(e.SourceId))
            .Select(e => new { e.SourceId, e.Amount.Amount, e.Amount.Currency, e.Amount.Rate })
            .ToListAsync(ct);
        var amountMap = amounts.GroupBy(x => x.SourceId)
            .ToDictionary(g => g.Key, g => g.First());

        var customerIds = profiles.SelectMany(k => new[] { k.KaynakCariId, k.HedefCariId }).Distinct().ToList();
        var names = (await db.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToListAsync(ct))
            .ToDictionary(c => c.Id, c => c.DisplayName);
        string Name(Guid id) => names.TryGetValue(id, out var n) && !string.IsNullOrWhiteSpace(n)
            ? n : "(bilinmeyen cari)";

        return profiles.Select(k =>
        {
            amountMap.TryGetValue(k.Id, out var t);
            return new CustomerTransferRowDto(
                k.Id, k.Tarih, k.Vade,
                k.KaynakCariId, Name(k.KaynakCariId), k.HedefCariId, Name(k.HedefCariId),
                t?.Amount ?? 0m, t?.Currency ?? "TRY", t?.Rate ?? 1m,
                k.MakbuzNo, k.Sube, k.IslemYapan, k.Aciklama);
        }).ToList();
    }

    public async Task<CustomerStatementResult> GetAccountStatementAsync(
        Guid customerId, CustomerStatementFilter? filter = null, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var floor = db.AccountLedgerEntries.AsNoTracking()
            .Where(e => e.AccountType == LedgerAccountType.Cari && e.AccountRef == customerId);

        if (filter is null || filter.BosMu)
            return new CustomerStatementResult(0m, await floor.OrderBy(e => e.EntryDateUtc).ToListAsync(ct));

        // Tarih DIŞI daraltmalar hem görünen satırlara hem DEVİR'e uygulanır: devir "aynı süzgeçten
        // geçen önceki hareketlerin toplamı" olmalı, yoksa yürüyen bakiye tutmaz.
        var filtered = floor;

        if (!string.IsNullOrWhiteSpace(filter.Doviz))
        {
            var d = filter.Doviz.Trim().ToUpperInvariant();
            filtered = filtered.Where(e => e.Amount.Currency.ToUpper() == d);
        }
        if (!string.IsNullOrWhiteSpace(filter.SourceType))
        {
            var st = filter.SourceType.Trim();
            filtered = filtered.Where(e => e.SourceType == st);
        }
        if (filter.KiraDurum is { } status)
        {
            // Kira bağı DEFTERDE YOK: tahsilat/ödeme satırının SourceId'si CashTransaction'ı
            // gösterir, kira bağı orada (RentalId). Kira bağı olmayan satırlar (fatura, ceza,
            // araç satışı…) bu filtre açıkken listeden düşer — kasıtlı.
            var rentalIds = db.Rentals.Where(r => r.Durum == status).Select(r => r.Id);
            var txIds = db.CashTransactions
                .Where(t => t.RentalId != null && rentalIds.Contains(t.RentalId.Value))
                .Select(t => t.Id);
            filtered = filtered.Where(e => txIds.Contains(e.SourceId));
        }

        var carryForward = 0m;
        if (filter.Bas is { } start)
        {
            // SignedBase türetilmiş (mapped değil) → SQL'de yazılamaz; Debit/Credit ayrı toplanır.
            var previousItems = filtered.Where(e => e.EntryDateUtc < start);
            var debit = await previousItems.Where(e => e.Direction == LedgerDirection.Debit)
                .SumAsync(e => (decimal?)(e.Amount.Amount * e.Amount.Rate), ct) ?? 0m;
            var credit = await previousItems.Where(e => e.Direction == LedgerDirection.Credit)
                .SumAsync(e => (decimal?)(e.Amount.Amount * e.Amount.Rate), ct) ?? 0m;
            carryForward = debit - credit;

            filtered = filtered.Where(e => e.EntryDateUtc >= start);
        }
        if (filter.Bit is { } bit) filtered = filtered.Where(e => e.EntryDateUtc <= bit);

        return new CustomerStatementResult(carryForward, await filtered.OrderBy(e => e.EntryDateUtc).ToListAsync(ct));
    }

    public async Task<Dictionary<Guid, int>> GetRentalTransactionCountsAsync(
        IReadOnlyCollection<Guid> rentalIds, CancellationToken ct = default)
    {
        if (rentalIds.Count == 0) return [];
        await using var db = await _factory.CreateDbContextAsync(ct);
        // Ters kayıtlar DAHİL sayılır: sayaç monoton artar → ters-kayıt-sonrası yeniden-tahsilat
        // yeni anahtar üretir (Tahsilat-toplamı eski değere dönebilirdi — o yüzden toplam değil SAYI).
        return await db.CashTransactions.AsNoTracking()
            .Where(t => t.RentalId != null && rentalIds.Contains(t.RentalId.Value))
            .GroupBy(t => t.RentalId!.Value)
            .Select(g => new { g.Key, Adet = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Adet, ct);
    }
}
