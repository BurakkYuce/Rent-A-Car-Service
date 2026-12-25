namespace RentACar.PublicSite.Components.Themes;

/// <summary>Addresses of a car photo. The uploaded original (up to 2 MB) is never offered to a page: a phone with a sharp
/// screen would choose it from a srcset.</summary>
public static class VehiclePhotoUrls
{
    /// <summary>Long edge 400 px.</summary>
    public static string Thumb(Guid id) => $"/foto/{id}/thumb";

    /// <summary>Long edge 1000 px.</summary>
    public static string Medium(Guid id) => $"/foto/{id}/medium";

    /// <summary>Use together with <c>sizes</c>.</summary>
    public static string SrcSet(Guid id) => $"{Thumb(id)} 400w, {Medium(id)} 1000w";
}
