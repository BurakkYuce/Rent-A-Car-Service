using RentACar.Domain.Entities;

namespace RentACar.Application.SiteDesign;

/// <summary>Fixed definition of one home page section.</summary>
/// <param name="DefaultTitle">Title shown when the company wrote none; null = the site builds it (Welcome: from the area).</param>
/// <param name="DefaultText">Text shown when the company wrote none; null = nothing is shown.</param>
/// <param name="AllowsImage">Whether the section can have an image.</param>
/// <param name="MaxText">Text limit.</param>
public sealed record SiteSectionDefinition(SiteSectionKind Kind, string? DefaultTitle, string? DefaultText = null,
    bool AllowsImage = false, int MaxText = SiteSectionCatalog.MaxText);

/// <summary>
/// Default section texts, the ONLY source: the site prints them and the ERP shows them as placeholders, so staff see what an
/// empty field produces. They only describe how the system works and never promise anything on the company's behalf (no
/// "24/7", "cheapest" or "full insurance" here).
/// </summary>
public static class SiteSectionCatalog
{
    public const int MaxTitle = 120;
    public const int MaxText = 4_000;
    /// <summary>The welcome subtitle stays short: every theme must be able to print it over the image.</summary>
    public const int MaxWelcomeText = 300;

    public static readonly IReadOnlyList<SiteSectionDefinition> All =
    [
        new(SiteSectionKind.Welcome, null, AllowsImage: true, MaxText: MaxWelcomeText),
        new(SiteSectionKind.Announcement, "Duyuru"),
        new(SiteSectionKind.Fleet, "Filomuz"),
        // Steps are separated by an empty line; the first line is the step's title. All three describe the real flow
        // (search, request, approval); "a request, not a reservation" is stated on purpose.
        new(SiteSectionKind.HowItWorks, "Nasıl kiralanır?",
            "Aracı seçin\nTarihlerinizi girin; o aralıkta müsait araçları ve gün sayısına göre toplam fiyatı görün.\n\n"
            + "Talep bırakın\nAdınız ve telefonunuzla kısa formu doldurun. Bu bir rezervasyon değil, talep kaydıdır.\n\n"
            + "Ekip sizi arasın\nTalebiniz onaylanınca sözleşmeniz hazırlanır ve aracınızı teslim alırsınız."),
        new(SiteSectionKind.Terms, "Kiralama koşulları"),
        new(SiteSectionKind.About, "Hakkımızda", AllowsImage: true),
        new(SiteSectionKind.Reviews, "Google yorumları"),
        new(SiteSectionKind.Branches, "Bizi nerede bulursunuz?"),
        new(SiteSectionKind.Blog, "Blog yazıları"),
        new(SiteSectionKind.Faq, "Sık sorulan sorular"),
        new(SiteSectionKind.Contact, "Uygun aracı birlikte bulalım",
            "Tarihlerinizi girin, müsait araçları görün; ya da doğrudan bize ulaşın."),
    ];

    public static SiteSectionDefinition For(SiteSectionKind kind) => All[(int)kind];
}
