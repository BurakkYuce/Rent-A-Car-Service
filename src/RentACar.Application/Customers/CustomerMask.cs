using RentACar.Domain.Entities;

namespace RentACar.Application.Customers;

/// <summary>
/// KVKK mask for customer names/contacts in report rows, shared by the web API, the exports and the external API. Report
/// services build the name from <c>DisplayName</c> and do not read the anonymity flags, so the endpoint resolves them again.
/// <list type="bullet">
/// <item>Row with a known id: that customer's own flags (<c>AnonimAd/AnonimTelefon/AnonimMail</c>).</item>
/// <item>Row with only a name: masked when it matches the display name of any customer flagged <c>AnonimAd</c>. A
/// non-anonymous namesake is masked too — the safe direction.</item>
/// </list>
/// </summary>
/// <param name="customers">Customers whose ids appear in the rows; only the flags are read.</param>
/// <param name="anonymousNames">Customers flagged <c>AnonimAd</c>; only the display name is read.</param>
public sealed class CustomerMask(IEnumerable<Customer> customers, IEnumerable<Customer> anonymousNames)
{
    private readonly Dictionary<Guid, Customer> _customers = customers.ToDictionary(c => c.Id);
    private readonly HashSet<string> _anonymousNames = anonymousNames.Select(c => c.DisplayName).ToHashSet(StringComparer.Ordinal);

    /// <summary>Visible name; the fixed label when anonymous, "—" when there is no name.</summary>
    public string Name(Guid? id, string? name)
        => id is { } i && _customers.TryGetValue(i, out var c) ? CustomerAnonymity.Name(name ?? "—", c.AnonimAd) : Name(name);

    /// <summary>Row without an id: masked by name.</summary>
    public string Name(string? name) => name is null ? "—" : CustomerAnonymity.Name(name, _anonymousNames.Contains(name));

    /// <summary>Same as <see cref="Name(string?)"/>, but a missing name stays <c>null</c>.</summary>
    public string? NameOrNull(string? name) => name is null ? null : Name(name);

    public string? Phone(Guid id, string? phone) => _customers.GetValueOrDefault(id)?.AnonimTelefon == true ? null : phone;

    public string? Email(Guid id, string? email) => _customers.GetValueOrDefault(id)?.AnonimMail == true ? null : email;
}
