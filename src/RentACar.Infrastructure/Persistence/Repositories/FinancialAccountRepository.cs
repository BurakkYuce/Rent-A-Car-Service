using Microsoft.EntityFrameworkCore;
using Npgsql;
using RentACar.Application.Common;
using RentACar.Application.FinancialAccounts;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;

namespace RentACar.Infrastructure.Persistence.Repositories;

/// <summary>
/// IFinancialAccountRepository: kısa-ömürlü context'ler (factory). Tenant izolasyonu RLS + query
/// filter ile otomatik. Kod benzersizliği DB unique index ile; ihlal (23505) ValidationException.
/// </summary>
public sealed class FinancialAccountRepository(IDbContextFactory<AppDbContext> factory) : IFinancialAccountRepository
{
    private readonly IDbContextFactory<AppDbContext> _factory = factory;

    public async Task<IReadOnlyList<FinancialAccount>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.FinancialAccounts.AsNoTracking().OrderBy(a => a.Kod).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FinancialAccount>> ListActiveAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.FinancialAccounts.AsNoTracking().Where(a => a.Aktif).OrderBy(a => a.Ad).ToListAsync(ct);
    }

    public async Task<FinancialAccount?> FindAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.FinancialAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
    }

    public async Task<bool> CodeExistsAsync(string code, Guid? excludeId = null, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var k = code.Trim().ToUpperInvariant();
        return await db.FinancialAccounts.AsNoTracking()
            .Where(a => a.Kod == k && (excludeId == null || a.Id != excludeId))
            .AnyAsync(ct);
    }

    public async Task CreateAsync(FinancialAccount account, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        db.FinancialAccounts.Add(account);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ValidationException($"'{account.Kod}' kodlu hesap zaten var.");
        }
    }

    public async Task<bool> UpdateAsync(Guid id, Action<FinancialAccount> apply, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var account = await db.FinancialAccounts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null) return false;

        apply(account);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ValidationException($"'{account.Kod}' kodlu hesap zaten var.");
        }
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var account = await db.FinancialAccounts.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (account is null) return false;

        db.FinancialAccounts.Remove(account);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        // FAZ-29 adversarial M2: gider kayıtlarına FK eklendikten sonra KULLANILAN bir hesabı
        // silmek FK ihlali üretiyor; uç yalnız ValidationException yakaladığı için kullanıcı
        // sebebini göremeden hata sayfası alıyordu (FAZ-29 ÖNCESİNDE çalışan bir akış).
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            throw new ValidationException("Bu hesap kayıtlarda kullanılıyor; silmek yerine pasife alın.");
        }
        return true;
    }

    /// <summary>
    /// FAZ-50 adversarial M2 — hesabın defterde izi var mı. Kasa/Banka bacaklarında AccountRef
    /// bu hesabın kimliğidir; ayrıca nakit belgesinde HesapId olarak da geçer (belge yazıldı ama
    /// defter bacağı legacy kaldıysa da yakalansın).
    /// </summary>
    public async Task<bool> HasLedgerHistoryAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        if (await db.AccountLedgerEntries.AsNoTracking().AnyAsync(e => e.AccountRef == id, ct)) return true;
        return await db.CashTransactions.AsNoTracking().AnyAsync(t => t.HesapId == id, ct);
    }

    public async Task<IReadOnlyList<string>> LedgerCurrenciesAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.AccountLedgerEntries.AsNoTracking().Where(e => e.AccountRef == id).Select(e => e.Amount.Currency)
            .Union(db.CashTransactions.AsNoTracking().Where(t => t.HesapId == id).Select(t => t.Amount.Currency))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<LedgerAccountType>> LedgerTypesAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        return await db.AccountLedgerEntries.AsNoTracking().Where(e => e.AccountRef == id).Select(e => e.AccountType).Distinct().ToListAsync(ct);
    }

    // F11.1a — IVersionedRepository<FinancialAccount> (generic RowVersion helper).
    public Task<string?> GetVersionAsync(Guid id, CancellationToken ct = default) => RowVersion.ReadAsync<FinancialAccount>(_factory, id, ct);

    public Task<IReadOnlyDictionary<Guid, string>> GetVersionsAsync(CancellationToken ct = default) => RowVersion.ReadAllAsync<FinancialAccount>(_factory, ct);

    public Task<bool> UpdateAsync(Guid id, string expectedVersion, Action<FinancialAccount> apply, CancellationToken ct = default)
        => RowVersion.UpdateAsync(_factory, id, expectedVersion, apply, a => $"'{a.Kod}' kodlu hesap zaten var.", ct);
}
