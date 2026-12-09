using Microsoft.EntityFrameworkCore;
using Pharmacy.Api.Contracts;
using Pharmacy.Api.Data;
using Pharmacy.Api.Domain;

namespace Pharmacy.Api.Services;

public sealed class InventoryService(PharmacyDbContext db, TimeProvider clock)
{
    public DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime.AddHours(4));

    public async Task<List<MedicineDto>> ListAsync(string? search, string? category, bool includeInactive, CancellationToken ct)
    {
        var q = db.Medicines.AsNoTracking().AsQueryable();
        if (!includeInactive) q = q.Where(x => x.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            q = q.Where(x => x.Name.ToUpper().Contains(term) || x.Sku.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(category)) q = q.Where(x => x.Category == category);
        var items = await q.Include(x => x.Batches).OrderBy(x => x.Name).ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public MedicineDto ToDto(Medicine m)
    {
        var today = Today;
        var available = m.Batches.Where(x => x.ExpiryDate > today && x.Quantity > 0).ToList();
        return new(m.Id, m.Sku, m.Name, m.Category, m.Price, m.ReorderLevel, m.IsActive,
            available.Sum(x => x.Quantity), m.Batches.Where(x => x.ExpiryDate <= today).Sum(x => x.Quantity),
            available.Select(x => (DateOnly?)x.ExpiryDate).Min());
    }

    public async Task<MedicineDto> SaveAsync(int? id, MedicineRequest request, CancellationToken ct)
    {
        var sku = request.Sku.Trim().ToUpperInvariant();
        if (await db.Medicines.AnyAsync(x => x.Sku == sku && x.Id != id, ct))
            throw new DomainException(409, "SKU already exists.");
        var m = id.HasValue ? await db.Medicines.Include(x => x.Batches).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException(404, "Medicine not found.") : new Medicine();
        m.Sku = sku; m.Name = request.Name.Trim(); m.Category = request.Category.Trim();
        m.Price = decimal.Round(request.Price, 2); m.ReorderLevel = request.ReorderLevel; m.Version = Guid.NewGuid();
        if (!id.HasValue) db.Medicines.Add(m);
        await db.SaveChangesAsync(ct);
        return ToDto(m);
    }

    public async Task<BatchDto> ReceiveAsync(ReceiveRequest request, CancellationToken ct)
    {
        if (request.ExpiryDate <= Today) throw new DomainException(400, "Expiry date must be in the future.");
        var m = await db.Medicines.FindAsync([request.MedicineId], ct) ?? throw new DomainException(404, "Medicine not found.");
        if (!m.IsActive) throw new DomainException(409, "Archived medicine cannot receive stock.");
        var supplier = await db.Suppliers.FindAsync([request.SupplierId], ct) ?? throw new DomainException(404, "Supplier not found.");
        var lot = request.LotNumber.Trim().ToUpperInvariant();
        if (await db.Batches.AnyAsync(x => x.MedicineId == m.Id && x.LotNumber == lot, ct))
            throw new DomainException(409, "Lot already exists for this medicine.");
        var now = clock.GetUtcNow().UtcDateTime;
        var batch = new Batch { Medicine = m, Supplier = supplier, LotNumber = lot, ExpiryDate = request.ExpiryDate, Quantity = request.Quantity, UnitCost = decimal.Round(request.UnitCost, 2), ReceivedAt = now };
        db.Batches.Add(batch);
        db.StockMovements.Add(new StockMovement { Batch = batch, Type = "RECEIPT", QuantityDelta = batch.Quantity, CreatedAt = now });
        m.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return ToDto(batch);
    }

    public BatchDto ToDto(Batch b) => new(b.Id, b.MedicineId, b.Medicine.Name, b.Supplier.Name, b.LotNumber, b.ExpiryDate, b.Quantity, b.UnitCost,
        b.Quantity == 0 ? "Depleted" : b.ExpiryDate <= Today ? "Expired" : b.ExpiryDate <= Today.AddDays(30) ? "Expiring" : "Available");
}
