using Microsoft.EntityFrameworkCore;
using Pharmacy.Api.Domain;

namespace Pharmacy.Api.Data;

public sealed class PharmacyDbContext(DbContextOptions<PharmacyDbContext> options) : DbContext(options)
{
    public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Medicine>(e =>
        {
            e.HasIndex(x => x.Sku).IsUnique();
            e.Property(x => x.Sku).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Category).HasMaxLength(60);
            e.Property(x => x.Price).HasPrecision(12, 2);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.ToTable(t => t.HasCheckConstraint("CK_Medicine_Values", "Price >= 0 AND ReorderLevel >= 0"));
        });
        model.Entity<Supplier>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Email).HasMaxLength(150);
            e.HasIndex(x => x.Name).IsUnique();
        });
        model.Entity<Batch>(e =>
        {
            e.HasIndex(x => new { x.MedicineId, x.LotNumber }).IsUnique();
            e.HasIndex(x => new { x.MedicineId, x.ExpiryDate });
            e.Property(x => x.LotNumber).HasMaxLength(48);
            e.Property(x => x.UnitCost).HasPrecision(12, 2);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne(x => x.Medicine).WithMany(x => x.Batches).HasForeignKey(x => x.MedicineId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Supplier).WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t => t.HasCheckConstraint("CK_Batch_Values", "Quantity >= 0 AND UnitCost >= 0"));
        });
        model.Entity<Sale>(e => { e.Property(x => x.Total).HasPrecision(14, 2); e.HasIndex(x => x.CreatedAt); });
        model.Entity<SaleLine>(e =>
        {
            e.Property(x => x.UnitPrice).HasPrecision(12, 2);
            e.Property(x => x.UnitCost).HasPrecision(12, 2);
            e.Property(x => x.MedicineName).HasMaxLength(120);
            e.Property(x => x.LotNumber).HasMaxLength(48);
            e.HasOne(x => x.Batch).WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<StockMovement>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(16);
            e.HasOne(x => x.Batch).WithMany().HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Sale).WithMany().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.CreatedAt);
        });
    }
}
