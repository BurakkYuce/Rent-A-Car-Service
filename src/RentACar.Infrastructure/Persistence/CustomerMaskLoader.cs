using Microsoft.EntityFrameworkCore;
using RentACar.Application.Customers;
using RentACar.Domain.Entities;

namespace RentACar.Infrastructure.Persistence;

/// <summary>Reads what <see cref="CustomerMask"/> needs; never touches the encrypted PII columns.</summary>
public static class CustomerMaskLoader
{
    /// <param name="ids">Customer ids in the rows; <c>null</c> when the rows carry only names.</param>
    public static async Task<CustomerMask> LoadCustomerMaskAsync(
        this IDbContextFactory<AppDbContext> dbf, IEnumerable<Guid>? ids, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var list = ids?.Distinct().ToList() ?? [];
        var customers = list.Count == 0 ? [] : await db.Customers.AsNoTracking().Where(c => list.Contains(c.Id))
            .Select(c => new Customer { Id = c.Id, AnonimAd = c.AnonimAd, AnonimTelefon = c.AnonimTelefon, AnonimMail = c.AnonimMail })
            .ToListAsync(ct);
        var anonymous = await db.Customers.AsNoTracking().Where(c => c.AnonimAd)
            .Select(c => new Customer { Tip = c.Tip, Unvan = c.Unvan, Ad = c.Ad, Soyad = c.Soyad }).ToListAsync(ct);
        return new CustomerMask(customers, anonymous);
    }
}
