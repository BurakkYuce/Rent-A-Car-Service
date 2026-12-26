using Microsoft.EntityFrameworkCore;
using RentACar.Application.Authorization;
using RentACar.Application.Common;
using RentACar.Application.Finance;
using RentACar.Infrastructure.Persistence;
using RentACar.Web.Api.Finance;
using RentACar.Web.Identity;

namespace RentACar.Web.Api.FinanceHub;

/// <summary>
/// <c>/api/ui/v1/finans/*</c> — F8.1a finans ekranları (1. yarı, PARA): kasa hub, nakit işlem, bakiye düzeltme,
/// cari virman, tek cari/çok cari toplu tahsilat, toplu gider, depozito, cari ekstre, otomatik tahsilat, dönem
/// kapanışı, kurlar. İş mantığı MEVCUT servislerde (Blazor karşılıklarıyla aynı yol); burada yalnız uç kuralları:
/// izin, kapsam, giriş sınırları (<c>errors[alan]</c>), idempotency anahtarı, KVKK görünen ad.
/// <para>Tahsilat/ödeme/depozito al/irat F4.4 uçlarıdır (<see cref="FinanceOpsApi"/>) — burada KOPYALANMAZ.</para>
/// <para><b>Idempotency (docs/api/idempotency-envanteri.md):</b> para yazan her uç işlem başına
/// <c>Idempotency-Key</c> ister (<see cref="IdempotencyBasligi.ZorunluAnahtar"/>; yoksa 400) — yapısal satırlar
/// (E08 ters kayıt, E20 otomatik tahsilat, E36 dönem kapanışı) hariç. Anahtarın sonucu envanter satırıdır:
/// E06/E07/E10/E11/E13 aynı içerik 200 aynı id, farklı içerik 409; E03/E05/E22 409.</para>
/// </summary>
public static partial class FinanceHubApi
{
    public static RouteGroupBuilder MapFinanceHubApi(this RouteGroupBuilder v1)
    {
        var g = v1.MapGroup("/finans").WithTags("Finans Hub");

        // Okuma: kurlar Blazor'da yalnız [Authorize] (her rol) — parite: üç izinden biri.
        var anyRead = g.MapGroup("").RequireAnyPermission(
            Permission.OperationsWrite, Permission.FinanceWrite, Permission.ViewReports);
        // Cari ekstre bakiye + tüm hareketleri (başka şubenin sözleşme no'ları dahil) gösterir → cari detaydaki
        // bakiye ile AYNI kapı: FinanceWrite ∨ ViewReports (Karar (5), 2026-09-25; Blazor paritesinden bilinçli sapma).
        var financeRead = g.MapGroup("").RequireAnyPermission(Permission.FinanceWrite, Permission.ViewReports);
        var write = g.MapGroup("").RequirePermission(Permission.FinanceWrite);

        MapCash(write);
        MapCustomer(write, financeRead);
        MapDeposit(write);
        MapPeriod(write);
        MapRates(write, anyRead);
        return g;
    }

    internal static readonly System.Globalization.CultureInfo Tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    // ------------------------------------------------------------------ giriş sınırları

    // Limits live in MoneyInputRules (shared with the external API); the short names keep the callers readable.
    internal static void AmountScale(decimal value, string field, int maxDecimals = 4) => MoneyInputRules.AmountScale(value, field, maxDecimals);
    internal static void RateScale(decimal? rate, string field = "kur") => MoneyInputRules.RateScale(rate, field);
    internal static string MoneyInput(decimal amount, string? currency, decimal? rate, string amountField = "tutar")
        => MoneyInputRules.Money(amount, currency, rate, amountField);
    internal static Task ResolvedBaseLimitAsync(
        RentACar.Application.ExchangeRates.ExchangeRateResolver rates, decimal amount, string currency, decimal? rate, DateTimeOffset? date,
        CancellationToken ct, string field = "tutar")
        => MoneyInputRules.ResolvedBaseAsync(rates, amount, currency, rate, date, ct, field);

    /// <summary>İsteğe bağlı metin: boş → null, aksi Trim; kolon uzunluğu aşılırsa alan hatası.</summary>
    internal static string? Text(string? value, int max, string field)
    {
        FinanceOpsApi.Text(value, max, field);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Cari kiracıda var mı (RLS + tenant filtresi; PII çözülmez). Yok/başka kiracı → 400 alan hatası.</summary>
    internal static async Task CustomerMustExistAsync(
        IDbContextFactory<AppDbContext> f, Guid id, string field, CancellationToken ct)
    {
        if (id == Guid.Empty) throw new ValidationException("Cari seçilmelidir.", field);
        await using var db = await f.CreateDbContextAsync(ct);
        if (!await db.Customers.AsNoTracking().AnyAsync(c => c.Id == id, ct))
            throw new ValidationException("Cari bulunamadı.", field);
    }

    /// <summary>DB'ye giden an UTC (Npgsql timestamptz; CLAUDE.md §6).</summary>
    internal static DateTimeOffset? Utc(DateTimeOffset? value) => value?.ToUniversalTime();
}
