using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Pharmacy.Api.Contracts;
using Pharmacy.Api.Data;
using Pharmacy.Api.Services;

namespace Pharmacy.Api.Controllers;

[ApiController]
[Route("api/sales")]
public sealed class SalesController(PharmacyDbContext db, SalesService sales) : ControllerBase
{
    [HttpGet]
    public async Task<List<SaleDto>> List(CancellationToken ct)
    {
        var rows = await db.Sales.AsNoTracking().Include(x => x.Lines).OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct);
        return rows.Select(SalesService.ToDto).ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<SaleDto> Get(int id, CancellationToken ct)
        => SalesService.ToDto(await db.Sales.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new DomainException(404, "Sale not found."));

    [HttpPost]
    public async Task<ActionResult<SaleDto>> Create(SaleRequest request, CancellationToken ct)
    {
        var sale = await sales.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = sale.Id }, sale);
    }
}

[ApiController]
[Route("api/reports")]
public sealed class ReportsController(PharmacyDbContext db, InventoryService inventory, TimeProvider clock) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var today = inventory.Today;
        var medicines = await inventory.ListAsync(null, null, false, ct);
        var batches = await db.Batches.AsNoTracking().Where(x => x.Quantity > 0).ToListAsync(ct);
        var start = today.AddDays(-6).ToDateTime(TimeOnly.MinValue).AddHours(-4);
        var sales = await db.Sales.AsNoTracking().Include(x => x.Lines).Where(x => x.CreatedAt >= start).ToListAsync(ct);
        var series = Enumerable.Range(0, 7).Select(i =>
        {
            var day = today.AddDays(i - 6);
            var rows = sales.Where(x => DateOnly.FromDateTime(x.CreatedAt.AddHours(4)) == day).ToList();
            return new { date = day, revenue = rows.Sum(x => x.Total), orders = rows.Count };
        }).ToList();
        return Ok(new
        {
            productCount = medicines.Count, availableUnits = medicines.Sum(x => x.Available),
            lowStock = medicines.Count(x => x.Available <= x.ReorderLevel),
            expiringBatches = batches.Count(x => x.ExpiryDate > today && x.ExpiryDate <= today.AddDays(30)),
            expiredUnits = batches.Where(x => x.ExpiryDate <= today).Sum(x => x.Quantity),
            revenue = sales.Sum(x => x.Total), grossProfit = sales.SelectMany(x => x.Lines).Sum(x => (x.UnitPrice - x.UnitCost) * x.Quantity),
            stockValue = batches.Where(x => x.ExpiryDate > today).Sum(x => x.UnitCost * x.Quantity),
            series, alerts = medicines.Where(x => x.Available <= x.ReorderLevel).OrderBy(x => x.Available).ToList(),
            today, generatedAt = clock.GetUtcNow()
        });
    }

    [HttpGet("movements")]
    public async Task<IActionResult> Movements(CancellationToken ct)
    {
        var rows = await db.StockMovements.AsNoTracking().OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(100)
            .Select(x => new { x.Id, medicine = x.Batch.Medicine.Name, x.Batch.LotNumber, x.Type, x.QuantityDelta, x.CreatedAt, x.SaleId }).ToListAsync(ct);
        return Ok(rows.Select(x => new { x.Id, x.medicine, x.LotNumber, x.Type, x.QuantityDelta, createdAt = DateTime.SpecifyKind(x.CreatedAt, DateTimeKind.Utc), x.SaleId }));
    }
}
