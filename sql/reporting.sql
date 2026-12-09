USE PharmacyManagement;
GO
CREATE OR ALTER VIEW dbo.vw_InventorySummary AS
SELECT m.Id, m.Sku, m.Name, m.Category, m.ReorderLevel,
       COALESCE(SUM(CASE WHEN b.ExpiryDate > CAST(DATEADD(hour,4,SYSUTCDATETIME()) AS date) THEN b.Quantity ELSE 0 END),0) AS AvailableUnits,
       COALESCE(SUM(CASE WHEN b.ExpiryDate <= CAST(DATEADD(hour,4,SYSUTCDATETIME()) AS date) THEN b.Quantity ELSE 0 END),0) AS ExpiredUnits,
       COALESCE(SUM(CASE WHEN b.ExpiryDate > CAST(DATEADD(hour,4,SYSUTCDATETIME()) AS date) THEN b.Quantity * b.UnitCost ELSE 0 END),0) AS StockCost
FROM dbo.Medicines m
LEFT JOIN dbo.Batches b ON b.MedicineId = m.Id
WHERE m.IsActive = 1
GROUP BY m.Id, m.Sku, m.Name, m.Category, m.ReorderLevel;
GO
CREATE OR ALTER PROCEDURE dbo.usp_ExpiryReport
    @Days int = 30
AS
BEGIN
    SET NOCOUNT ON;
    IF @Days NOT BETWEEN 1 AND 365
        THROW 50001, 'Days must be between 1 and 365.', 1;
    DECLARE @Today date = CAST(DATEADD(hour,4,SYSUTCDATETIME()) AS date);
    SELECT m.Sku, m.Name, b.LotNumber, b.ExpiryDate, b.Quantity,
           DATEDIFF(day,@Today,b.ExpiryDate) AS DaysRemaining
    FROM dbo.Batches b
    INNER JOIN dbo.Medicines m ON m.Id = b.MedicineId
    WHERE b.Quantity > 0 AND b.ExpiryDate > @Today
      AND b.ExpiryDate <= DATEADD(day,@Days,@Today)
    ORDER BY b.ExpiryDate, b.Id;
END;
GO
CREATE OR ALTER PROCEDURE dbo.usp_SalesReport
    @FromDate date,
    @ToDate date
AS
BEGIN
    SET NOCOUNT ON;
    IF @FromDate IS NULL OR @ToDate IS NULL OR @FromDate > @ToDate
        THROW 50002, 'Invalid date range.', 1;
    DECLARE @FromUtc datetime2 = DATEADD(hour,-4,CAST(@FromDate AS datetime2));
    DECLARE @ToUtc datetime2 = DATEADD(hour,-4,CAST(DATEADD(day,1,@ToDate) AS datetime2));
    SELECT CAST(DATEADD(hour,4,s.CreatedAt) AS date) AS SaleDate,
           COUNT(DISTINCT s.Id) AS Orders,
           SUM(l.Quantity) AS UnitsSold,
           SUM(l.Quantity*l.UnitPrice) AS Revenue,
           SUM(l.Quantity*(l.UnitPrice-l.UnitCost)) AS GrossProfit
    FROM dbo.Sales s
    INNER JOIN dbo.SaleLines l ON l.SaleId = s.Id
    WHERE s.CreatedAt >= @FromUtc AND s.CreatedAt < @ToUtc
    GROUP BY CAST(DATEADD(hour,4,s.CreatedAt) AS date)
    ORDER BY SaleDate;
END;
GO
SELECT * FROM dbo.vw_InventorySummary WHERE AvailableUnits <= ReorderLevel;
EXEC dbo.usp_ExpiryReport @Days = 30;
DECLARE @Today date = CAST(DATEADD(hour,4,SYSUTCDATETIME()) AS date);
DECLARE @From date = DATEADD(day,-6,@Today);
EXEC dbo.usp_SalesReport @FromDate = @From, @ToDate = @Today;
GO
