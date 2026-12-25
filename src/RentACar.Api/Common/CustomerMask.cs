using Microsoft.EntityFrameworkCore;
using RentACar.Application.Customers;
using RentACar.Domain.Entities;
using RentACar.Infrastructure.Persistence;

namespace RentACar.Api.Common;

/// <summary>
/// Rapor satırlarındaki cari adı/iletişimi için KVKK maskesi; kural web'in <c>CustomerMask</c>'ıyla aynı. Kimlikli satırda
/// carinin kendi bayrakları; yalnız ad taşıyan satırda anonim carilerin ad kümesi (aynı adlı açık cari de maskelenir).
/// </summary>
internal sealed class CustomerMask
{
    private readonly Dictionary<Guid, Customer> _flagged;
    private readonly HashSet<string> _anonymousNames;

    private CustomerMask(List<Customer> flagged)
    {
        _flagged = flagged.ToDictionary(c => c.Id);
        _anonymousNames = flagged.Where(c => c.AnonimAd).Select(c => c.DisplayName).ToHashSet(StringComparer.Ordinal);
    }

    public static async Task<CustomerMask> LoadAsync(IDbContextFactory<AppDbContext> dbf, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        return new CustomerMask(await db.Customers.AsNoTracking().Where(c => c.AnonimAd || c.AnonimTelefon || c.AnonimMail)
            .Select(c => new Customer
            {
                Id = c.Id, Tip = c.Tip, Unvan = c.Unvan, Ad = c.Ad, Soyad = c.Soyad,
                AnonimAd = c.AnonimAd, AnonimTelefon = c.AnonimTelefon, AnonimMail = c.AnonimMail,
            }).ToListAsync(ct));
    }

    public string Name(Guid id, string name) => CustomerAnonymity.Name(name, _flagged.GetValueOrDefault(id)?.AnonimAd == true);

    public string? Name(string? name) => name is null ? null : CustomerAnonymity.Name(name, _anonymousNames.Contains(name));

    public string? Phone(Guid id, string? phone) => _flagged.GetValueOrDefault(id)?.AnonimTelefon == true ? null : phone;

    public string? Email(Guid id, string? email) => _flagged.GetValueOrDefault(id)?.AnonimMail == true ? null : email;
}
