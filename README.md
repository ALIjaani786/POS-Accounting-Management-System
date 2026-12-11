# POS & Accounting Management System

A point of sale and double-entry accounting system for retail, built with **ASP.NET Core 10 MVC**, **Entity Framework Core** and **Microsoft SQL Server**. Sales, purchases, payments, inventory, expenses and payroll all post to one general ledger, so the Trial Balance, Profit and Loss Statement, Balance Sheet and Cash Flow Statement always come from the same data.

## Status

| Milestone | Scope | State |
|---|---|---|
| 1. Foundation | Layered solution, full SQL Server schema, Identity login, 5 roles with editable permissions, chart of accounts, journal posting engine, dashboard, settings, fiscal years, audit log | ✅ Done |
| 2. Operations | Products, categories, brands, units, warehouses, inventory (weighted average cost, adjustments, transfers, damages), customers, suppliers, POS, sales returns, purchases, payments | ✅ Done |
| 3. Accounting | Manual journals with approval and reversal, general ledger, Trial Balance, P&L, Balance Sheet and Cash Flow with comparatives and drill-down, year-end closing, expenses, employees, attendance, payroll and payslips | ✅ Done |
| 4. Reports | Dashboard charts, 16 business reports, PDF, Excel and CSV export of every report and statement | ✅ Done |

PDF export uses [QuestPDF](https://www.questpdf.com/license/) under its free Community licence, which covers businesses with under USD 1M annual revenue. A larger business needs a paid QuestPDF licence. Excel export uses ClosedXML (MIT) and the charts use Chart.js (MIT).

## Quick start (Windows)

You need:

* [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (included with Visual Studio 2026)
* SQL Server 2016 or newer (2019 or later recommended). The free **SQL Server Express** edition is fine.
* SQL Server Management Studio (SSMS), optional, to look at the database.

1. Clone the repository and open `PosAccounting.sln` in Visual Studio, or use the command line.
2. Check the connection string in `src/PosAccounting.Web/appsettings.json`. The default works with the default SQL Server instance on the same PC using Windows authentication:

   ```json
   "DefaultConnection": "Server=localhost;Database=PosAccountingDb;Trusted_Connection=True;TrustServerCertificate=True"
   ```

   For a named instance such as SQL Server Express use `Server=localhost\\SQLEXPRESS`. The SQL Server version must be 2016 or newer. For SQL authentication use `User Id=...;Password=...` instead of `Trusted_Connection=True`.
3. Run the web project.

   **In Visual Studio:** in Solution Explorer, right-click **PosAccounting.Web** and choose **Set as Startup Project**, then press **F5**. (The other projects are class libraries and can't be started on their own. If Visual Studio says "A project with an Output Type of Class Library cannot be started directly", a library project is set as the startup project.)

   **From the command line:**

   ```bash
   cd src/PosAccounting.Web
   dotnet run
   ```

   On first start the app creates the `PosAccountingDb` database, applies all migrations and seeds the reference data. You do not need to run any SQL scripts.
4. Open the URL printed in the console and sign in with:

   * **Email:** `admin@pos.local`
   * **Password:** `Admin@12345`

   Change this password straight away from the user menu (top right). You can set a different first-run admin in `appsettings.json` under `Seed`.

## Project structure

```
PosAccounting.sln
├── src/
│   ├── PosAccounting.Domain              Entities and enums. No dependencies.
│   │   ├── Common/                       BaseEntity, BusinessRuleException
│   │   ├── Entities/
│   │   │   ├── Accounting/               Account, FiscalYear, AccountingPeriod, JournalEntry, JournalEntryLine
│   │   │   ├── Catalog/                  Product, Category, Brand, Unit, Warehouse
│   │   │   ├── Inventory/                InventoryItem, StockMovement, StockAdjustment(Item)
│   │   │   ├── Sales/                    Sale, SaleItem, SalesReturn(Item)
│   │   │   ├── Purchases/                Purchase, PurchaseItem, PurchaseReturn(Item)
│   │   │   ├── Parties/                  Customer, Supplier, Payment
│   │   │   ├── Expenses/                 Expense, ExpenseCategory
│   │   │   ├── HR/                       Employee, Attendance, PayrollRun, PayrollDetail
│   │   │   └── System/                   BusinessSettings, DocumentSequence, Permission, AuditLog
│   │   └── Enums/                        One file per enum
│   ├── PosAccounting.Application         Service interfaces and request models (business contracts).
│   │   ├── Accounting/  Common/  Dashboard/  Security/
│   │   └── Operations/                   Sales/, Purchases/, Inventory/, Parties/
│   ├── PosAccounting.Infrastructure      Data access and business logic.
│   │   ├── Identity/                     ApplicationUser, ApplicationRole
│   │   ├── Persistence/                  AppDbContext, ModelConfiguration, DbInitializer, Migrations/
│   │   └── Services/                     Accounting/, Operations/, Common/
│   └── PosAccounting.Web                 ASP.NET Core MVC: controllers, views, view models, Bootstrap UI.
│       └── Infrastructure/Authorization/ Permission-based authorization
├── tests/
│   └── PosAccounting.Tests               Integration tests against a real SQL Server database.
└── docs/                                 Architecture, database, backup and testing guides.
```

Each class, record, interface and enum has its own file, named after it, in a folder for its module. Namespaces stay at the project level (for example `PosAccounting.Domain.Entities`), so moving a file between folders never breaks a `using`.

The layers only depend inwards: Web → Infrastructure → Application → Domain. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for how posting, permissions and auditing work.

## Using the point of sale

Open **Point of Sale** from the sidebar.

* Scan a barcode or type a name or SKU in the search box, then press **Enter**. You can also tap products in the grid.
* Change quantities and line discounts in the cart, and enter an invoice discount under the totals.
* Press **F9** (or Pay) to take payment. You can split one sale across cash, card and bank transfer. Change is worked out for cash.
* To sell on credit, pick a registered customer first. The unpaid part goes to their account, up to their credit limit. A credit limit of 0 means cash only.
* After the sale, print an 80 mm thermal receipt or an A4 tax invoice.

Keyboard: **F2** jumps to search, **F9** opens payment, **Enter** completes the sale and starts the next one.

## Default roles

| Role | Default access |
|---|---|
| Administrator | Everything, always |
| Manager | All operational modules and reports, but not users, roles, settings, account setup or journal approval |
| Cashier | Dashboard, POS, sales and customers |
| Accountant | Accounting, journals, financial statements, expenses, payroll and reports |
| Inventory Manager | Products, stock, purchases and suppliers |

Administrators can change any role's permissions under **Roles & Permissions**, and create new roles.

## Running the tests

The tests create a temporary database, run the real migrations (including the ledger triggers), and drop it afterwards. Point them at your server with the `POS_TEST_SQL` environment variable, without a database name:

```powershell
$env:POS_TEST_SQL = "Server=localhost\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True"
dotnet test
```

## Further documentation

* [Architecture and accounting rules](docs/ARCHITECTURE.md)
* [Database design, relationships and statement calculations](docs/DATABASE.md)
* [Database backup and recovery](docs/BACKUP_AND_RECOVERY.md)
* [Testing](docs/TESTING.md)
