using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Pharmacy.Api.Contracts;
using Pharmacy.Api.Data;
using Pharmacy.Api.Domain;
using Pharmacy.Api.Services;
using Xunit;

namespace Pharmacy.Tests;

public sealed class InventoryTests
{
    private static readonly TimeProvider Clock = new FixedClock();
    private static readonly DateOnly Today = new(2026, 12, 7);
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    }

    private sealed class TestDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");
        private DbContextOptions<PharmacyDbContext> Options => new DbContextOptionsBuilder<PharmacyDbContext>().UseSqlite(_connection).Options;
        public async Task InitializeAsync()
        {
            await _connection.OpenAsync();
            await using var db = CreateContext();
            await db.Database.EnsureCreatedAsync();
            var m = new Medicine { Sku = "TEST-01", Name = "Test product", Category = "Test", Price = 5m, ReorderLevel = 5 };
            var s = new Supplier { Name = "Test supplier", Email = "test@example.com" };
            db.AddRange(m, s);
            foreach (var (lot, qty, days) in new[] { ("EXPIRED", 100, -1), ("EARLY", 3, 7), ("LATE", 10, 30), ("TODAY", 20, 0) })
                db.Batches.Add(new Batch { Medicine = m, Supplier = s, LotNumber = lot, Quantity = qty, ExpiryDate = Today.AddDays(days), UnitCost = 2m, ReceivedAt = Clock.GetUtcNow().UtcDateTime });
            db.Medicines.Add(new Medicine { Sku = "TEST-02", Name = "Empty product", Category = "Test", Price = 3m });
            await db.SaveChangesAsync();
        }
        public PharmacyDbContext CreateContext() => new(Options);
        public ValueTask DisposeAsync() => _connection.DisposeAsync();
    }

    [Fact]
    public async Task Sale_UsesEarliestExpiryAndSkipsExpiredStock()
    {
        await using var fixture = new TestDatabase(); await fixture.InitializeAsync();
        await using var db = fixture.CreateContext();
        var id = await db.Medicines.Where(x => x.Sku == "TEST-01").Select(x => x.Id).SingleAsync();
        var sale = await new SalesService(db, Clock).CreateAsync(new([new(id, 5)]), default);
        Assert.Equal(25m, sale.Total);
        Assert.Equal(new[] { "EARLY", "LATE" }, sale.Lines.Select(x => x.LotNumber).ToArray());
        Assert.Equal(new[] { 3, 2 }, sale.Lines.Select(x => x.Quantity).ToArray());
        db.ChangeTracker.Clear();
        Assert.Equal(100, (await db.Batches.SingleAsync(x => x.LotNumber == "EXPIRED")).Quantity);
        Assert.Equal(20, (await db.Batches.SingleAsync(x => x.LotNumber == "TODAY")).Quantity);
        Assert.Equal(8, (await db.Batches.SingleAsync(x => x.LotNumber == "LATE")).Quantity);
        Assert.Equal(2, await db.StockMovements.CountAsync());
    }

    [Fact]
    public async Task FailedMultiItemSale_DoesNotPersistPartialChanges()
    {
        await using var fixture = new TestDatabase(); await fixture.InitializeAsync();
        await using (var db = fixture.CreateContext())
        {
            var ids = await db.Medicines.OrderBy(x => x.Id).Select(x => x.Id).ToListAsync();
            var error = await Assert.ThrowsAsync<DomainException>(() => new SalesService(db, Clock).CreateAsync(new([new(ids[0], 2), new(ids[1], 1)]), default));
            Assert.Equal(409, error.Status);
        }
        await using var fresh = fixture.CreateContext();
        Assert.Equal(0, await fresh.Sales.CountAsync());
        Assert.Equal(0, await fresh.StockMovements.CountAsync());
        Assert.Equal(3, (await fresh.Batches.SingleAsync(x => x.LotNumber == "EARLY")).Quantity);
    }

    [Fact]
    public async Task Receive_RejectsExpiredLot()
    {
        await using var fixture = new TestDatabase(); await fixture.InitializeAsync();
        await using var db = fixture.CreateContext();
        var error = await Assert.ThrowsAsync<DomainException>(() => new InventoryService(db, Clock).ReceiveAsync(new(1, 1, "NEW-LOT", Today, 5, 2m), default));
        Assert.Equal(400, error.Status);
        Assert.Equal(4, await db.Batches.CountAsync());
    }

    [Fact]
    public async Task Receive_CreatesBatchAndStockMovement()
    {
        await using var fixture = new TestDatabase(); await fixture.InitializeAsync();
        await using var db = fixture.CreateContext();
        var id = await db.Medicines.Where(x => x.Sku == "TEST-01").Select(x => x.Id).SingleAsync();
        var supplierId = await db.Suppliers.Select(x => x.Id).SingleAsync();
        var batch = await new InventoryService(db, Clock).ReceiveAsync(new(id, supplierId, "NEW-LOT", Today.AddDays(90), 7, 2m), default);
        Assert.Equal(7, batch.Quantity);
        Assert.Equal(7, (await db.StockMovements.SingleAsync()).QuantityDelta);
        Assert.Equal("RECEIPT", (await db.StockMovements.SingleAsync()).Type);
    }

    [Fact]
    public async Task StaleBatchVersion_IsRejected()
    {
        await using var fixture = new TestDatabase(); await fixture.InitializeAsync();
        await using var first = fixture.CreateContext(); await using var second = fixture.CreateContext();
        var a = await first.Batches.SingleAsync(x => x.LotNumber == "EARLY");
        var b = await second.Batches.SingleAsync(x => x.LotNumber == "EARLY");
        a.Quantity--; a.Version = Guid.NewGuid(); await first.SaveChangesAsync();
        b.Quantity--; b.Version = Guid.NewGuid();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task Inventory_SeparatesSellableAndExpiredQuantities()
    {
        await using var fixture = new TestDatabase(); await fixture.InitializeAsync();
        await using var db = fixture.CreateContext();
        var rows = await new InventoryService(db, Clock).ListAsync("TEST-01", null, false, default);
        var item = Assert.Single(rows);
        Assert.Equal(13, item.Available);
        Assert.Equal(120, item.Expired);
        Assert.Equal(Today.AddDays(7), item.NextExpiry);
    }
}
