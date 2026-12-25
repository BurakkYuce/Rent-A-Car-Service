using Microsoft.Extensions.Caching.Memory;
using RentACar.Domain.Common;

namespace RentACar.PublicSite;

/// <summary>What the visitor typed about themselves in a request that was refused, so that the form can show it again.</summary>
public sealed record BookingRequestDraft(string FullName, string Phone, string Email, string Note);

/// <summary>
/// Keeps a refused request for ten minutes in the memory of this server. The browser gets only a random key (HttpOnly cookie);
/// personal data never travels in the address. The tenant is part of the cache key.
/// </summary>
public sealed class BookingRequestDrafts(IMemoryCache cache, ITenantContext tenant)
{
    private const string Cookie = "talep-taslak";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public void Keep(HttpContext http, BookingRequestDraft typed)
    {
        // The limits of the form fields: a longer value did not come from the form.
        static string Cut(string s, int max) => s.Length > max ? s[..max] : s;
        var key = Guid.NewGuid();
        cache.Set(CacheKey(key), new BookingRequestDraft(Cut(typed.FullName, 160), Cut(typed.Phone, 32), Cut(typed.Email, 160), Cut(typed.Note, 2000)), Lifetime);
        http.Response.Cookies.Append(Cookie, key.ToString("N"), new CookieOptions
        {
            HttpOnly = true, Secure = http.Request.IsHttps, SameSite = SameSiteMode.Strict, Path = "/rezervasyon-talebi", MaxAge = Lifetime, IsEssential = true,
        });
    }

    public BookingRequestDraft? Read(HttpContext? http) => Key(http) is { } key ? cache.Get<BookingRequestDraft>(CacheKey(key)) : null;

    /// <summary>After a request that was accepted: the next person at this browser must not see the name and the phone.</summary>
    public void Forget(HttpContext http)
    {
        if (Key(http) is not { } key) return;
        cache.Remove(CacheKey(key));
        http.Response.Cookies.Delete(Cookie, new CookieOptions { Path = "/rezervasyon-talebi" });
    }

    private static Guid? Key(HttpContext? http) => Guid.TryParseExact(http?.Request.Cookies[Cookie], "N", out var key) ? key : null;

    private (string, Guid?, Guid) CacheKey(Guid key) => (Cookie, tenant.TenantId, key);
}
