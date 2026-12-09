using System.ComponentModel.DataAnnotations;

namespace Pharmacy.Api.Contracts;

public sealed record MedicineRequest(
    [Required, StringLength(32, MinimumLength = 2)] string Sku,
    [Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, StringLength(60, MinimumLength = 2)] string Category,
    [Range(typeof(decimal), "0.01", "100000")] decimal Price,
    [Range(0, 100000)] int ReorderLevel);

public sealed record SupplierRequest(
    [Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, EmailAddress, StringLength(150)] string Email);

public sealed record ReceiveRequest(
    [Range(1, int.MaxValue)] int MedicineId,
    [Range(1, int.MaxValue)] int SupplierId,
    [Required, StringLength(48, MinimumLength = 2)] string LotNumber,
    DateOnly ExpiryDate,
    [Range(1, 100000)] int Quantity,
    [Range(typeof(decimal), "0.01", "100000")] decimal UnitCost);

public sealed record SaleItemRequest([Range(1, int.MaxValue)] int MedicineId, [Range(1, 100000)] int Quantity);
public sealed record SaleRequest([Required, MinLength(1), MaxLength(50)] List<SaleItemRequest> Items);
public sealed record MedicineDto(int Id, string Sku, string Name, string Category, decimal Price, int ReorderLevel, bool IsActive, int Available, int Expired, DateOnly? NextExpiry);
public sealed record BatchDto(int Id, int MedicineId, string MedicineName, string SupplierName, string LotNumber, DateOnly ExpiryDate, int Quantity, decimal UnitCost, string Status);
public sealed record SaleLineDto(string MedicineName, string LotNumber, int Quantity, decimal UnitPrice, decimal LineTotal);
public sealed record SaleDto(int Id, DateTime CreatedAt, decimal Total, IReadOnlyList<SaleLineDto> Lines);
