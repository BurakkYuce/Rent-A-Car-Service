namespace RentACar.Application.TenantSettings;

/// <summary>
/// Themes the company can choose for its website (<c>TenantSettings.SiteTemasi</c>). The keys are PERMANENT: they are
/// stored in the database and used in the site's <c>?tema=</c> preview parameter. A new theme is added here and in
/// PublicSite's <c>SiteThemes</c> (a structural test keeps the two equal).
///
/// <para>Themes that were removed keep a permanent alias (<see cref="LegacyAliases"/>): shared <c>?tema=</c> links, a PUT
/// of an old client and a value read before the data migration all lead to today's theme. An old key is never stored and
/// is not in <see cref="All"/>. Data migrations so far: <c>RenameSiteThemeKeys</c>, <c>RetireOldSiteThemes</c>,
/// <c>MoveSitesToTheFourNewThemes</c>.</para>
/// </summary>
public static class SiteThemeKeys
{
    public const string Ufuk = "ufuk";
    public const string Tabela = "tabela";
    public const string Kadran = "kadran";
    public const string Otopark = "otopark";

    /// <summary>Not chosen or unknown.</summary>
    public const string Default = Ufuk;

    /// <summary>Keys that can be stored, in the order shown in the ERP (default first).</summary>
    public static readonly IReadOnlyList<string> All = [Ufuk, Tabela, Kadran, Otopark];

    /// <summary>Old key to today's key. PERMANENT, never delete a row. No chain: every old key leads straight to a theme of
    /// today, so removing a theme later means changing every row that points to it.</summary>
    public static readonly IReadOnlyDictionary<string, string> LegacyAliases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["anahtar"] = Ufuk,
        ["pazar"] = Ufuk,
        ["tarife"] = Ufuk,
        ["kiyas"] = Tabela,
        ["rota"] = Tabela,
        ["kontuar"] = Tabela,
        ["paket"] = Kadran,
        ["vitrin"] = Kadran,
    };

    /// <summary>Canonical key, or null for an empty or unknown value. An old key becomes its replacement.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim().ToLowerInvariant();
        if (All.Contains(v)) return v;
        return LegacyAliases.TryGetValue(v, out var current) ? current : null;
    }
}
