# MedStock — Pharmacy Management System

A local pharmacy inventory and sales application using C#, ASP.NET Core Web API, EF Core and a responsive browser-based management panel. The default database is SQLite; SQL Server is supported through configuration. All seed records are fictional.

## Features

- Product catalogue: create, edit, search, filter and archive empty products.
- Supplier directory and stock receipt with unique lot numbers and expiry validation.
- FEFO (first-expire, first-out) allocation: a sale can consume several lots of the same product.
- Expired stock exclusion and write-off with an inventory movement record.
- Transactional sales, server-side pricing and cost snapshots, and optimistic concurrency tokens.
- Dashboard: available units, low stock, expiry alerts, revenue, gross profit and stock cost.
- Receipt detail and a chronological stock-movement audit trail.
- OpenAPI JSON, sample HTTP requests, SQL Server reporting scripts and six xUnit tests.

## Quick start — Windows / VS Code

1. Install the **.NET 10 SDK** (not just the runtime): https://dotnet.microsoft.com/download/dotnet/10.0
2. In VS Code install **C# Dev Kit** (`ms-dotnettools.csdevkit`). The SQL Server and REST Client extensions are optional.
3. Extract the ZIP, open the `PharmacyManagement` folder in VS Code, and open a new terminal in that folder.

```powershell
dotnet --version
dotnet restore Pharmacy.slnx
dotnet build Pharmacy.slnx
dotnet run --project src/Pharmacy.Api --launch-profile http
```

Open http://localhost:5080. The OpenAPI document is at http://localhost:5080/openapi/v1.json. There is no Node.js, npm, separate frontend server or Visual Studio IDE requirement. SQLite creates a local `pharmacy.db` file on first run; the application inserts demonstration records. The first restore needs internet access to NuGet.

Use F5 with the `Pharmacy API` debug profile, or stop the terminal with Ctrl+C. To reset only the SQLite demo, stop the app and remove its `pharmacy.db` file (and `-wal` / `-shm` files if present) in the working directory. This destroys local demo data.

## SQL Server mode (optional, recommended for T-SQL practice)

Install SQL Server Express/Developer and connect using the MSSQL extension for VS Code or SSMS. Start the database engine. For the default local Express named instance and Windows authentication:

```powershell
$env:DatabaseProvider = 'SqlServer'
$env:ConnectionStrings__SqlServer = 'Server=localhost\SQLEXPRESS;Database=PharmacyManagement;Trusted_Connection=True;TrustServerCertificate=True'
dotnet run --project src/Pharmacy.Api --launch-profile http
```

Change the server name if your instance is different (for example `localhost` for a default instance). The local account must be allowed to create a database, or an administrator must provide an empty database and sufficient schema permissions. `TrustServerCertificate=True` is only for this local demo. No production credentials belong in the repository.

After the first successful SQL Server startup, connect to `PharmacyManagement` and execute `sql/reporting.sql` in the MSSQL extension or SSMS. It installs a view and two stored procedures and demonstrates how to query them. The dashboard itself uses EF Core; it does not call these procedures. The SQLite database and SQL Server database are separate.

```sql
SELECT * FROM dbo.vw_InventorySummary;
EXEC dbo.usp_ExpiryReport @Days = 30;
EXEC dbo.usp_SalesReport @FromDate = '2026-12-01', @ToDate = '2026-12-31';
```

To switch back, stop the app and run:

```powershell
Remove-Item Env:DatabaseProvider -ErrorAction SilentlyContinue
Remove-Item Env:ConnectionStrings__SqlServer -ErrorAction SilentlyContinue
dotnet run --project src/Pharmacy.Api --launch-profile http
```

## API

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/medicines?search=&category=&includeInactive=false` | Search catalogue |
| GET | `/api/medicines/{id}` | Product details |
| POST | `/api/medicines` | Create product |
| PUT | `/api/medicines/{id}` | Update product |
| DELETE | `/api/medicines/{id}` | Archive product with no remaining stock |
| GET | `/api/batches` | Batch register |
| POST | `/api/batches` | Receive stock |
| POST | `/api/batches/{id}/write-off` | Write off expired batch |
| GET / POST | `/api/suppliers` | List / create supplier |
| GET / POST | `/api/sales` | List / create sales |
| GET | `/api/sales/{id}` | Receipt and allocation details |
| GET | `/api/reports/dashboard` | Operational metrics |
| GET | `/api/reports/movements` | Latest 100 movements |

Use `Pharmacy.http` with the REST Client extension, or Postman. Example: create a sale using actual IDs from GET `/api/medicines`.

```json
{"items":[{"medicineId":1,"quantity":2}]}
```

HTTP 400 denotes invalid input, 404 missing records, 409 business-rule or data conflicts and 500 unexpected failures. Invalid DTO fields receive ASP.NET Core validation details. Monetary calculations use `decimal` and the stored cost/price at sale time.

## Architecture

```text
src/Pharmacy.Api/
  Controllers/   HTTP endpoints and status codes
  Contracts/     Validated requests and response DTOs
  Services/      Inventory and sales business rules, error handling
  Domain/        Medicine, Supplier, Batch, Sale, SaleLine, StockMovement
  Data/          EF Core mapping, indexes, constraints and seed data
  wwwroot/       HTML, CSS and JavaScript dashboard
sql/             T-SQL reporting view and stored procedures
tests/           xUnit tests with isolated SQLite databases
```

Relationship model: Medicine 1:N Batch; Supplier 1:N Batch; Sale 1:N SaleLine; Batch 1:N SaleLine; Batch 1:N StockMovement. A stock movement optionally references a sale. SKU and (MedicineId, LotNumber) have unique indexes. Batch versions and product versions detect conflicting writes; failed sales are not committed. Expiry dates are compared in Baku business time (UTC+4), and a lot expiring today is treated as non-sellable in this demo.

## Tests

```powershell
dotnet test Pharmacy.slnx
```

The tests cover FEFO, expired-stock exclusion, multi-item rollback, receiving valid and invalid lots, stock counts and optimistic concurrency. Tests use a real in-memory SQLite database, not mocked EF Core. Run the tests before demonstrating the project. See `INTERVIEW_AZ.md` for a walkthrough.

## Scope and limitations

This is a single-location portfolio application for local use, not a production pharmacy or dispensing system. It has no authentication, role enforcement, patient records, payment processing, returns, production audit identity or regulatory integrations. It uses EnsureCreated for initial schema setup rather than versioned migrations; it is not suitable for upgrading a populated production database. Reporting queries load bounded or small demo datasets into memory; pagination and more database-side aggregation would be appropriate at scale. SQL Server support requires a separately configured database instance. The T-SQL scripts are optional and are not automatically installed. Use fictional data only; do not expose the application to a public network without authentication and deployment hardening.

## Verification

JavaScript syntax and project/configuration file structure were checked in the packaging environment. A browser smoke test with mocked API responses passed for navigation, medicine search, form dialogs and sale request payloads. The preview image uses illustrative sales data, not actual API results. The .NET SDK and NuGet network access were unavailable there, so C# compilation, xUnit execution, API end-to-end execution and SQL Server validation still need to be performed locally. Do not treat the test suite as a report of passed tests.
