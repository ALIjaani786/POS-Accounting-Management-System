# POS & Accounting Management System

A point of sale and double-entry accounting system for retail, built with **ASP.NET Core 8 MVC**, **Entity Framework Core** and **Microsoft SQL Server**. Sales, purchases, payments, inventory, expenses and payroll all post to one general ledger, so the Trial Balance, Profit and Loss Statement, Balance Sheet and Cash Flow Statement always come from the same data.

## Status

| Milestone | Scope | State |
|---|---|---|
| 1. Foundation | Layered solution, full SQL Server schema, Identity login, 5 roles with editable permissions, chart of accounts, journal posting engine, dashboard, settings, fiscal years, audit log | ✅ Done |
| 2. Operations | Products, categories, inventory (weighted average cost), customers, suppliers, POS, sales returns, purchases | Planned |
| 3. Accounting | Manual journals UI, general ledger, trial balance, P&L, balance sheet, cash flow, expenses, payroll | Planned |
| 4. Reports | Charts, 15 reports with PDF/Excel/CSV export, deployment guide | Planned |

## Quick start (Windows)

You need:

* [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
* SQL Server 2019 or newer. The free **SQL Server Express** edition is fine.
* SQL Server Management Studio (SSMS), optional, to look at the database.

1. Clone the repository and open `PosAccounting.sln` in Visual Studio 2022, or use the command line.
2. Check the connection string in `src/PosAccounting.Web/appsettings.json`. The default works with a local SQL Server Express instance using Windows authentication:

   ```json
   "DefaultConnection": "Server=localhost\\SQLEXPRESS;Database=PosAccountingDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
   ```

   For the full SQL Server edition use `Server=localhost`. For SQL authentication use `User Id=...;Password=...` instead of `Trusted_Connection=True`.
3. Run the web project:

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
│   ├── PosAccounting.Domain          Entities and enums. No dependencies.
│   ├── PosAccounting.Application     Interfaces, DTOs, permission and role definitions.
│   ├── PosAccounting.Infrastructure  EF Core DbContext, migrations, Identity, services, seeding.
│   └── PosAccounting.Web             ASP.NET Core MVC: controllers, views, authorisation, Bootstrap UI.
├── tests/
│   └── PosAccounting.Tests           Integration tests against a real SQL Server database.
└── docs/                             Architecture, database, backup and testing guides.
```

The layers only depend inwards: Web → Infrastructure → Application → Domain. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for how posting, permissions and auditing work.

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
* [Database backup and recovery](docs/BACKUP_AND_RECOVERY.md)
* [Testing](docs/TESTING.md)
