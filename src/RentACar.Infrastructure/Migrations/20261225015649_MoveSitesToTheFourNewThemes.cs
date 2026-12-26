using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RentACar.Infrastructure.Migrations
{
    /// <summary>
    /// The three site themes Anahtar, Kıyas and Paket were replaced by four new ones (DATA only, no schema change): stored
    /// <c>Ayarlar.SiteTemasi</c> values become <c>ufuk</c>, <c>tabela</c> or <c>kadran</c>, the same mapping as
    /// <c>SiteThemeKeys.LegacyAliases</c>. Older keys (pazar, rota, vitrin, tarife, kontuar) are mapped too, for a value written by hand.
    /// A stored palette that is not one of the new theme's palettes becomes NULL, which shows the theme's default; an
    /// empty theme counts as the default theme. The company's own brand colour is not touched.
    ///
    /// <para>RLS: "Ayarlar" is under FORCE and racar_owner has no BYPASSRLS, so the UPDATE would silently see no row
    /// without the NO FORCE / FORCE bracket (same transaction).</para>
    ///
    /// <para>Down: the previous code rejects a settings save with an unknown theme key, so keys go back to the closest old
    /// theme (Otopark has none: NULL, the default) and the palette is emptied. The original choice cannot be restored.</para>
    /// </summary>
    public partial class MoveSitesToTheFourNewThemes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE \"Ayarlar\" NO FORCE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("""
                UPDATE "Ayarlar"
                SET "SiteTemasi" = CASE lower(btrim("SiteTemasi"))
                                       WHEN 'kiyas' THEN 'tabela'
                                       WHEN 'rota' THEN 'tabela'
                                       WHEN 'kontuar' THEN 'tabela'
                                       WHEN 'paket' THEN 'kadran'
                                       WHEN 'vitrin' THEN 'kadran'
                                       ELSE 'ufuk'
                                   END
                WHERE lower(btrim("SiteTemasi")) IN
                      ('anahtar', 'pazar', 'tarife', 'kiyas', 'rota', 'kontuar', 'paket', 'vitrin');
                """);
            migrationBuilder.Sql("""
                UPDATE "Ayarlar"
                SET "SitePaleti" = NULL
                WHERE "SitePaleti" IS NOT NULL
                  AND NOT CASE lower(btrim("SiteTemasi"))
                              WHEN 'tabela' THEN lower(btrim("SitePaleti")) IN ('otoyol', 'devlet', 'havalimani', 'sehirici')
                              WHEN 'kadran' THEN lower(btrim("SitePaleti")) IN ('sari', 'kirmizi', 'kobalt', 'beyaz')
                              WHEN 'otopark' THEN lower(btrim("SitePaleti")) IN ('mavi', 'yesil', 'mor', 'pembe')
                              ELSE lower(btrim("SitePaleti")) IN ('ege', 'gunbatimi', 'karadeniz', 'kapadokya')
                          END;
                """);
            migrationBuilder.Sql("ALTER TABLE \"Ayarlar\" FORCE ROW LEVEL SECURITY;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE \"Ayarlar\" NO FORCE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("""
                UPDATE "Ayarlar"
                SET "SiteTemasi" = CASE lower(btrim("SiteTemasi"))
                                       WHEN 'ufuk' THEN 'anahtar'
                                       WHEN 'tabela' THEN 'kiyas'
                                       WHEN 'kadran' THEN 'paket'
                                   END,
                    "SitePaleti" = NULL
                WHERE lower(btrim("SiteTemasi")) IN ('ufuk', 'tabela', 'kadran', 'otopark') OR "SitePaleti" IS NOT NULL;
                """);
            migrationBuilder.Sql("ALTER TABLE \"Ayarlar\" FORCE ROW LEVEL SECURITY;");
        }
    }
}
