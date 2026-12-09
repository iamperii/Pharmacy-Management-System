using Microsoft.EntityFrameworkCore;
using Pharmacy.Api.Contracts;
using Pharmacy.Api.Data;
using Pharmacy.Api.Domain;

namespace Pharmacy.Api.Services;

public sealed class SalesService(PharmacyDbContext db, TimeProvider clock)
{
    public async Task<SaleDto> CreateAsync(SaleRequest request, CancellationToken ct)
    {
        if (request.Items is null || request.Items.Count is < 1 or > 50 || request.Items.Any(x => x is null || x.MedicineId <= 0 || x.Quantity is < 1 or > 100000))
            throw new DomainException(400, "Provide between 1 and 50 valid sale items.");
        var items = request.Items.GroupBy(x => x.MedicineId).Select(g => new { Id = g.Key, Quantity = g.Sum(x => x.Quantity) }).OrderBy(x => x.Id).ToList();
        var now = clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now.AddHours(4));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var sale = new Sale { CreatedAt = now };
        foreach (var item in items)
        {
            var medicine = await db.Medicines.Include(x => x.Batches).SingleOrDefaultAsync(x => x.Id == item.Id && x.IsActive, ct)
                ?? throw new DomainException(404, "Active medicine not found.");
            var batches = medicine.Batches.Where(x => x.Quantity > 0 && x.ExpiryDate > today).OrderBy(x => x.ExpiryDate).ThenBy(x => x.Id).ToList();
            if (batches.Sum(x => x.Quantity) < item.Quantity)
                throw new DomainException(409, $"Insufficient sellable stock for {medicine.Name}.");
            var remaining = item.Quantity;
            foreach (var batch in batches)
            {
                if (remaining == 0) break;
                var taken = Math.Min(batch.Quantity, remaining);
                batch.Quantity -= taken; batch.Version = Guid.NewGuid(); remaining -= taken;
                sale.Lines.Add(new SaleLine { Batch = batch, MedicineName = medicine.Name, LotNumber = batch.LotNumber, Quantity = taken, UnitPrice = medicine.Price, UnitCost = batch.UnitCost });
                db.StockMovements.Add(new StockMovement { Batch = batch, Sale = sale, Type = "SALE", QuantityDelta = -taken, CreatedAt = now });
            }
            medicine.Version = Guid.NewGuid();
        }
        sale.Total = sale.Lines.Sum(x => x.UnitPrice * x.Quantity);
        db.Sales.Add(sale);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ToDto(sale);
    }

    public static SaleDto ToDto(Sale s) => new(s.Id, DateTime.SpecifyKind(s.CreatedAt, DateTimeKind.Utc), s.Total,
        s.Lines.Select(x => new SaleLineDto(x.MedicineName, x.LotNumber, x.Quantity, x.UnitPrice, x.UnitPrice * x.Quantity)).ToList());
}
