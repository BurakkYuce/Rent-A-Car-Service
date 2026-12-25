using Microsoft.EntityFrameworkCore;
using RentACar.Domain.Common;
using RentACar.Domain.Entities;
using RentACar.Infrastructure.Persistence;
using RentACar.IntegrationTests.Infrastructure;

namespace RentACar.IntegrationTests;

/// <summary>
/// Model guard — çok-kiracılık güvenlik kapsamı. AppDbContext'in inline config'leri
/// Configurations/ altına bölündü ve HasQueryFilter MERKEZİ jenerik döngüye taşındı
/// (OnModelCreating). Bu test, o döngünün kapsamını modelden bağımsız oracle ile doğrular:
/// ITenantOwned olan HER entity'de tenant query filter'ı VAR olmalı (biri bile atlanırsa
/// sessiz çapraz-tenant sızıntı riski), ITenantOwned OLMAYAN platform entity'lerinde
/// (Tenant / TenantDomain / User / KurKaydi) filter OLMAMALI.
/// </summary>
[Collection("postgres")]
public sealed class ModelGuardTests(PostgresFixture fx)
{
    private AppDbContext CreateContext()
    {
        // Fixture'ın KISITLI app bağlantısı (racar_app) + scheduler deseniyle aynı
        // SystemTenantContext — üretimdeki gibi tenant'lı bir context örneği kurar.
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fx.AppConnectionString)
            .Options;
        var identity = new SystemTenantContext { TenantId = Guid.NewGuid() };
        return new AppDbContext(options, identity, identity);
    }

    [Fact]
    public void Her_ITenantOwned_entity_tenant_query_filter_tasir()
    {
        using var db = CreateContext();

        var missingItems = db.Model.GetEntityTypes()
            .Where(et => et.BaseType is null
                         && typeof(ITenantOwned).IsAssignableFrom(et.ClrType)
                         && et.GetDeclaredQueryFilters().Count == 0)
            .Select(et => et.ClrType.Name)
            .ToList();

        Assert.True(missingItems.Count == 0,
            "Tenant filter'ı OLMAYAN ITenantOwned entity'ler (çapraz-tenant sızıntı riski): "
            + string.Join(", ", missingItems));
    }

    [Fact]
    public void Platform_entityleri_filtresiz_ve_kapsam_disinda_kimse_yok()
    {
        using var db = CreateContext();

        // Filter taşımayan entity'ler TAM OLARAK platform tabloları olmalı — ne eksik ne fazla.
        var unfiltered = db.Model.GetEntityTypes()
            .Where(et => et.BaseType is null && et.GetDeclaredQueryFilters().Count == 0)
            .Select(et => et.ClrType)
            .OrderBy(t => t.Name)
            .ToList();

        // PR-B: PlatformBelge/PlatformBelgeHedef eklendi — platformdan tenant'lara PDF dağıtımı.
        // PR-C: PaylasimLink eklendi — anonim sözleşme linki token'ı RLS'li tablodan ÇÖZÜLEMEZ
        //       (GUC set edilmemiş istekte sorgu sessizce 0 satır döner), bu yüzden platform tablosu.
        //       PDF'in kendisi SozlesmePdf'te ve O tenant-owned + RLS'li (kişisel veri orada).
        // Bu liste bilinçli olarak ELLE tutuluyor: yeni bir filtresiz (=RLS'siz) tablo eklemek,
        // izolasyonun uygulama katmanına taşınması demek ve bu testi güncellemeyi ZORUNLU kılıyor.
        // 2026-08-17: KullaniciIzinIstisna eklendi — istisnalar LOGIN sırasında (tenant GUC'u
        //       henüz yokken) okunup claim'e yazılır; merkezi filtre o okumayı boş döndürürdü.
        //       Users ile aynı komut-bazlı RLS deseni (SELECT GUC-boşken açık, yazma tenant-kilitli).
        Type[] expectedPlatform =
        [
            typeof(KullaniciIzinIstisna), typeof(KurKaydi), typeof(PaylasimLink),
            typeof(PlatformBelge), typeof(PlatformBelgeHedef),
            typeof(Tenant), typeof(TenantDomain), typeof(User),
        ];
        Assert.Equal(expectedPlatform, unfiltered);

        // Platform entity'leri ITenantOwned DEĞİL (merkezi döngü onlara dokunmaz).
        Assert.All(unfiltered, t => Assert.False(typeof(ITenantOwned).IsAssignableFrom(t)));
    }

    /// <summary>
    /// İkinci savunma katmanı: EF filtresi unutulsa ya da ham SQL çalışsa bile DB başka kiracıyı göstermemeli.
    /// RLS bloğu migration'a ELLE yazıldığı için (EF üretmez) unutulabilir; beklenen liste modelden, gerçek durum
    /// pg_catalog'dan okunur.
    /// </summary>
    [Fact]
    public async Task Her_kiraci_tablosunda_RLS_FORCE_ve_tenant_isolation_politikasi_var()
    {
        await using var db = CreateContext();
        var owned = db.Model.GetEntityTypes()
            .Where(et => typeof(ITenantOwned).IsAssignableFrom(et.ClrType))
            .Select(et => et.GetTableName()!).ToHashSet();
        var live = await TablesAsync(db);

        var broken = owned.Where(t => !live.TryGetValue(t, out var s) || s != new RlsState(true, true, true))
            .Select(t => $"{t}: {(live.TryGetValue(t, out var s) ? s.ToString() : "tablo yok")}").Order().ToList();
        Assert.True(broken.Count == 0, "RLS'i eksik kiracı tabloları:\n  " + string.Join("\n  ", broken));

        // TenantId taşıdığı hâlde kiracı kuralına uymayan tablolar: her biri gerekçesiyle AÇIKÇA yazılır.
        var exceptions = new Dictionary<string, RlsState>
        {
            // Login, kiracı henüz bilinmezken okur → SELECT politikası GUC boşken açık, yazma kiracıya kilitli
            // (users_*, istisna_* komut-bazlı politikaları). FORCE yok: owner/seeder kiracılar arası yazar.
            ["Users"] = new(true, false, false),
            ["KullaniciIzinIstisnalari"] = new(true, false, false),
            // Host başlığından kiracı bulunur: GUC henüz yok, RLS çözümlemeyi boş döndürürdü.
            ["TenantDomains"] = new(false, false, false),
            // Anonim sözleşme bağlantısı da kiracısız istekte çözülür; belgenin kendisi SozlesmePdf'te ve RLS'li.
            ["PaylasimLinkler"] = new(false, false, false),
            // Platform konsolu bütün kiracılara PDF dağıtır; racar_app'in yalnız SELECT yetkisi var.
            ["PlatformBelgeHedefler"] = new(false, false, false),
            // Tek seferlik saat kayması düzeltmesinin defteri: racar_app'e HİÇ yetki verilmedi.
            ["SaatKaymasiDuzeltmeleri"] = new(false, false, false),
        };
        var unlisted = (await TenantColumnTablesAsync(db)).Where(t => !owned.Contains(t)).ToDictionary(t => t, t => live[t]);
        Assert.Equal(exceptions.OrderBy(x => x.Key), unlisted.OrderBy(x => x.Key));
    }

    private sealed record RlsState(bool Enabled, bool Forced, bool TenantIsolation);

    /// <summary>Politika yalnız adıyla değil içeriğiyle sayılır: bütün komutlar, TenantId ↔ app.tenant_id eşitliği,
    /// hem USING hem (varsa) WITH CHECK, ve onu gevşeten ikinci bir politika yok.</summary>
    private static async Task<Dictionary<string, RlsState>> TablesAsync(AppDbContext db)
    {
        const string sql = """
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity,
                   (SELECT count(*) = 1 AND bool_and(p.policyname = 'tenant_isolation' AND p.cmd = 'ALL'
                        AND p.qual LIKE '%"TenantId" = %app.tenant_id%'
                        AND COALESCE(p.with_check, p.qual) LIKE '%"TenantId" = %app.tenant_id%')
                    FROM pg_policies p WHERE p.schemaname = 'public' AND p.tablename = c.relname)
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p')
            """;
        var result = new Dictionary<string, RlsState>();
        await using var cmd = await CommandAsync(db, sql);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            result[reader.GetString(0)] = new(reader.GetBoolean(1), reader.GetBoolean(2), !reader.IsDBNull(3) && reader.GetBoolean(3));
        return result;
    }

    private static async Task<List<string>> TenantColumnTablesAsync(AppDbContext db)
    {
        // pg_attribute (information_schema DEĞİL): racar_app'in yetkisi olmayan tablo da listelensin.
        const string sql = """
            SELECT c.relname FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p') AND a.attname = 'TenantId' AND NOT a.attisdropped
            """;
        var result = new List<string>();
        await using var cmd = await CommandAsync(db, sql);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync()) result.Add(reader.GetString(0));
        return result;
    }

    private static async Task<System.Data.Common.DbCommand> CommandAsync(AppDbContext db, string sql)
    {
        await db.Database.OpenConnectionAsync();
        var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = sql;
        return cmd;
    }

    [Fact]
    public void Filter_kapsami_ITenantOwned_sayisiyla_birebir()
    {
        using var db = CreateContext();

        var entityTypes = db.Model.GetEntityTypes().Where(et => et.BaseType is null).ToList();
        var tenantOwned = entityTypes.Count(et => typeof(ITenantOwned).IsAssignableFrom(et.ClrType));
        var filtered = entityTypes.Count(et => et.GetDeclaredQueryFilters().Count > 0);

        // Bölme öncesi durum: 68 inline HasQueryFilter == 68 ITenantOwned entity (bağımsız sayım).
        // Merkezi döngü aynı kapsamı üretmeli; yeni entity eklendikçe iki sayı birlikte artar.
        Assert.Equal(tenantOwned, filtered);
        Assert.True(tenantOwned >= 68, $"ITenantOwned entity sayısı geriledi: {tenantOwned} < 68");
    }
}
