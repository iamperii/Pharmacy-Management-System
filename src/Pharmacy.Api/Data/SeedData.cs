using Microsoft.EntityFrameworkCore;
using Pharmacy.Api.Domain;

namespace Pharmacy.Api.Data;

public static class SeedData
{
    public static async Task InitializeAsync(PharmacyDbContext db, TimeProvider clock)
    {
        if (await db.Suppliers.AnyAsync() || await db.Medicines.AnyAsync()) return;
        var now = clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now.AddHours(4));
        var suppliers = new[] { new Supplier { Name = "Caspian Medical Supply", Email = "orders@caspian.example" }, new Supplier { Name = "Atlas Pharma Distribution", Email = "orders@atlas.example" } };
        db.Suppliers.AddRange(suppliers);
        var items = new (string Sku, string Name, string Category, decimal Price, int Min, int Qty, int Days)[]
        {
            ("MED-1001", "Paracetamol 500 mg", "Pain relief", 3.50m, 30, 120, 210),
            ("MED-1002", "Ibuprofen 200 mg", "Pain relief", 5.20m, 25, 12, 180),
            ("MED-1003", "Vitamin C 500 mg", "Vitamins", 8.90m, 20, 85, 24),
            ("MED-1004", "Magnesium 250 mg", "Vitamins", 11.40m, 15, 42, 320),
            ("MED-1005", "Saline nasal spray", "Personal care", 6.80m, 20, 9, 90),
            ("MED-1006", "Digital thermometer", "Medical devices", 14.90m, 10, 35, 730),
            ("MED-1007", "Sterile gauze 10 cm", "First aid", 2.40m, 40, 60, 400),
            ("MED-1008", "Antiseptic wipes", "First aid", 4.60m, 15, 18, -5)
        };
        for (var i = 0; i < items.Length; i++)
        {
            var x = items[i];
            var m = new Medicine { Sku = x.Sku, Name = x.Name, Category = x.Category, Price = x.Price, ReorderLevel = x.Min };
            db.Medicines.Add(m);
            AddBatch(m, suppliers[i % 2], $"LOT-{i + 101}", x.Qty, x.Days, decimal.Round(x.Price * .65m, 2));
            if (i == 0) AddBatch(m, suppliers[1], "LOT-101B", 25, 14, 2.10m);
        }
        await db.SaveChangesAsync();
        void AddBatch(Medicine m, Supplier supplier, string lot, int qty, int days, decimal cost)
        {
            var b = new Batch { Medicine = m, Supplier = supplier, LotNumber = lot, ExpiryDate = today.AddDays(days), Quantity = qty, UnitCost = cost, ReceivedAt = now.AddDays(-40) };
            db.Batches.Add(b);
            db.StockMovements.Add(new StockMovement { Batch = b, Type = "RECEIPT", QuantityDelta = qty, CreatedAt = b.ReceivedAt });
        }
    }
}
