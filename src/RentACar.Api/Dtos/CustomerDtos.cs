using RentACar.Application.Customers;
using RentACar.Domain.Entities;
using RentACar.Domain.Enums;

namespace RentACar.Api.Dtos;

/// <summary>
/// Cari yanıt modeli (DisplayName türetilmiş; enum string).
/// KVKK, same rule as the web card: the national id is never returned (only <c>TcKimlikVar</c>); an individual's tax number
/// may be the national id, so it is withheld too (<c>VergiNoVar</c>); fields of an <c>Anonim*</c>-flagged group are
/// <c>null</c> and the display name is <see cref="CustomerAnonymity.NameLabel"/>.
/// </summary>
public sealed record CustomerResponse(
    Guid Id, CustomerType Tip, string DisplayName,
    string? Ad, string? Soyad, bool TcKimlikVar,
    string? Unvan, string? VergiDairesi, string? VergiNo, bool VergiNoVar,
    string? CepTel, string? Email, string? Il, string? Ilce, string? Adres,
    string? Tarife, int VadeGun, decimal RiskLimiti, bool KaraListe, bool Pasif,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? UpdatedAtUtc)
{
    public static CustomerResponse From(Customer c) => new(
        c.Id, c.Tip, CustomerAnonymity.Name(c.DisplayName, c.AnonimAd),
        c.AnonimAd ? null : c.Ad, c.AnonimAd ? null : c.Soyad,
        !string.IsNullOrEmpty(c.TcKimlik) || !string.IsNullOrEmpty(c.TcKimlikHash),
        c.AnonimAd ? null : c.Unvan, c.VergiDairesi, TaxNumberHidden(c) ? null : c.VergiNo, !string.IsNullOrEmpty(c.VergiNo),
        c.AnonimTelefon ? null : c.CepTel, c.AnonimMail ? null : c.Email,
        c.AnonimAdres ? null : c.Il, c.AnonimAdres ? null : c.Ilce, c.AnonimAdres ? null : c.Adres,
        c.Tarife, c.VadeGun, c.RiskLimiti, c.KaraListe, c.Pasif, c.CreatedAtUtc, c.UpdatedAtUtc);

    /// <summary>Tax number is hidden for individuals and for any value with 11 digits (a national id typed into this field in old records).</summary>
    internal static bool TaxNumberHidden(Customer c)
        => c.Tip == CustomerType.Bireysel || c.VergiNo?.Count(char.IsAsciiDigit) == 11;
}

/// <summary>
/// Cari oluştur/güncelle istek modeli.
/// PUT fully replaces visible fields (<c>null</c> = clear); for fields NOT shown in the response <c>null</c> = keep and
/// <c>""</c> = clear (national id, hidden tax number, <c>Anonim*</c> groups).
/// </summary>
public sealed class CustomerRequest
{
    public CustomerType Tip { get; set; } = CustomerType.Bireysel;
    public string? Ad { get; set; }
    public string? Soyad { get; set; }
    public string? TcKimlik { get; set; }
    public string? Unvan { get; set; }
    public string? VergiDairesi { get; set; }
    public string? VergiNo { get; set; }
    public string? CepTel { get; set; }
    public string? Email { get; set; }
    public string? Il { get; set; }
    public string? Ilce { get; set; }
    public string? Adres { get; set; }
    public string? Tarife { get; set; }
    public int VadeGun { get; set; }
    public decimal RiskLimiti { get; set; }
    public bool KaraListe { get; set; }
    public bool Pasif { get; set; }

    /// <param name="stored">Decrypted record on update; <c>null</c> on create.</param>
    public CustomerInput ToInput(Customer? stored = null)
    {
        var input = stored is null ? new CustomerInput() : Copy(stored);
        var hidden = stored ?? new Customer { Tip = CustomerType.Kurumsal }; // nothing is hidden on create
        static string? Keep(string? value, bool isHidden, string? old) => value is null && isHidden ? old : value;

        input.Tip = Tip;
        input.Ad = Keep(Ad, hidden.AnonimAd, hidden.Ad);
        input.Soyad = Keep(Soyad, hidden.AnonimAd, hidden.Soyad);
        input.Unvan = Keep(Unvan, hidden.AnonimAd, hidden.Unvan);
        input.TcKimlik = TcKimlik ?? hidden.TcKimlik;
        input.VergiDairesi = VergiDairesi;
        input.VergiNo = Keep(VergiNo, CustomerResponse.TaxNumberHidden(hidden), hidden.VergiNo);
        input.CepTel = Keep(CepTel, hidden.AnonimTelefon, hidden.CepTel);
        input.Email = Keep(Email, hidden.AnonimMail, hidden.Email);
        input.Il = Keep(Il, hidden.AnonimAdres, hidden.Il);
        input.Ilce = Keep(Ilce, hidden.AnonimAdres, hidden.Ilce);
        input.Adres = Keep(Adres, hidden.AnonimAdres, hidden.Adres);
        input.Tarife = Tarife;
        input.VadeGun = VadeGun;
        input.RiskLimiti = RiskLimiti;
        input.KaraListe = KaraListe;
        input.Pasif = Pasif;
        return input;
    }

    /// <summary>
    /// The service update is a FULL replace: fields missing from this contract (licence/passport no, KVKK consent and
    /// anonymity flags, IBAN, contacts…) would be wiped by PUT unless carried over from the record. Copied by name, so a new
    /// field is kept automatically. <c>Sifre</c> has no counterpart (empty = unchanged).
    /// </summary>
    private static CustomerInput Copy(Customer stored)
    {
        var input = new CustomerInput
        {
            Kisiler = stored.Kisiler.OrderBy(k => k.Sira).Select(k => new CustomerContactInput
            { AdSoyad = k.AdSoyad, Telefon = k.Telefon, Mail = k.Mail, Gorev = k.Gorev }).ToList(),
        };
        foreach (var target in typeof(CustomerInput).GetProperties())
            if (typeof(Customer).GetProperty(target.Name) is { } source && source.PropertyType == target.PropertyType)
                target.SetValue(input, source.GetValue(stored));
        return input;
    }
}
