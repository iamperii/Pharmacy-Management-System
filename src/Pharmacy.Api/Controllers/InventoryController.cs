using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Pharmacy.Api.Contracts;
using Pharmacy.Api.Data;
using Pharmacy.Api.Domain;
using Pharmacy.Api.Services;

namespace Pharmacy.Api.Controllers;

[ApiController]
[Route("api/medicines")]
public sealed class MedicinesController(PharmacyDbContext db, InventoryService inventory) : ControllerBase
{
    [HttpGet]
    public Task<List<MedicineDto>> List([FromQuery] string? search, [FromQuery] string? category, [FromQuery] bool includeInactive, CancellationToken ct)
        => inventory.ListAsync(search, category, includeInactive, ct);

    [HttpGet("{id:int}")]
    public async Task<MedicineDto> Get(int id, CancellationToken ct)
        => inventory.ToDto(await db.Medicines.AsNoTracking().Include(x => x.Batches).SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException(404, "Medicine not found."));

    [HttpPost]
    public async Task<ActionResult<MedicineDto>> Create(MedicineRequest request, CancellationToken ct)
    {
        var item = await inventory.SaveAsync(null, request, ct);
        return CreatedAtAction(nameof(Get), new { id = item.Id }, item);
    }

    [HttpPut("{id:int}")]
    public Task<MedicineDto> Update(int id, MedicineRequest request, CancellationToken ct) => inventory.SaveAsync(id, request, ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Archive(int id, CancellationToken ct)
    {
        var item = await db.Medicines.FindAsync([id], ct) ?? throw new DomainException(404, "Medicine not found.");
        if (await db.Batches.AnyAsync(x => x.MedicineId == id && x.Quantity > 0, ct))
            throw new DomainException(409, "Remove remaining stock before archiving this medicine.");
        item.IsActive = false; item.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/batches")]
public sealed class BatchesController(PharmacyDbContext db, InventoryService inventory, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<List<BatchDto>> List(CancellationToken ct)
    {
        var rows = await db.Batches.AsNoTracking().Include(x => x.Medicine).Include(x => x.Supplier).OrderBy(x => x.ExpiryDate).ThenBy(x => x.Id).ToListAsync(ct);
        return rows.Select(inventory.ToDto).ToList();
    }

    [HttpPost]
    public async Task<ActionResult<BatchDto>> Receive(ReceiveRequest request, CancellationToken ct)
        => StatusCode(201, await inventory.ReceiveAsync(request, ct));

    [HttpPost("{id:int}/write-off")]
    public async Task<IActionResult> WriteOff(int id, CancellationToken ct)
    {
        var b = await db.Batches.Include(x => x.Medicine).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new DomainException(404, "Batch not found.");
        if (b.ExpiryDate > inventory.Today || b.Quantity == 0) throw new DomainException(409, "Only expired stock with a positive quantity can be written off.");
        db.StockMovements.Add(new StockMovement { Batch = b, Type = "WRITE_OFF", QuantityDelta = -b.Quantity, CreatedAt = clock.GetUtcNow().UtcDateTime });
        b.Quantity = 0; b.Version = Guid.NewGuid(); b.Medicine.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}

[ApiController]
[Route("api/suppliers")]
public sealed class SuppliersController(PharmacyDbContext db) : ControllerBase
{
    [HttpGet]
    public Task<List<Supplier>> List(CancellationToken ct) => db.Suppliers.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);

    [HttpPost]
    public async Task<ActionResult<Supplier>> Create(SupplierRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await db.Suppliers.AnyAsync(x => x.Name == name, ct)) throw new DomainException(409, "Supplier already exists.");
        var supplier = new Supplier { Name = name, Email = request.Email.Trim() };
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(ct);
        return StatusCode(201, supplier);
    }
}
