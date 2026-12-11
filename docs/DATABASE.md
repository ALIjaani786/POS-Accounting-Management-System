# Database design

SQL Server database, built with Entity Framework Core 10 migrations. This document lists every table, how the tables relate, the rules the database enforces on its own, and how the financial statements are calculated from it.

## Project layers

| Layer asked for | Project | What lives there |
|---|---|---|
| Database entities | `PosAccounting.Domain` | Entity classes (`Entities/<Module>/<Entity>.cs`) and enums (`Enums/`). No dependencies on EF Core or ASP.NET. |
| Business logic | `PosAccounting.Application` (interfaces, request models, permissions, system account keys) and `PosAccounting.Infrastructure/Services` (implementations) | Journal posting, sales, purchases, inventory, payments, dashboard |
| Data access | `PosAccounting.Infrastructure/Persistence` | `AppDbContext`, `ModelConfiguration` (keys, precision, indexes, constraints), migrations, seed data |
| Presentation | `PosAccounting.Web` | ASP.NET Core MVC controllers, Razor views, Bootstrap, JavaScript |

Dependencies point inwards only: Web → Infrastructure → Application → Domain.

## Connecting to SQL Server

The connection string is `ConnectionStrings:DefaultConnection` in `src/PosAccounting.Web/appsettings.json`. The default value is for the default SQL Server instance on the same PC with Windows login:

```
Server=localhost;Database=PosAccountingDb;Trusted_Connection=True;TrustServerCertificate=True
```

For a SQL login, use `Server=...;Database=PosAccountingDb;User Id=...;Password=...;TrustServerCertificate=True`. To keep the password out of the file, set the environment variable `ConnectionStrings__DefaultConnection` instead.

On startup the app applies any pending migrations and seeds the reference data, so a blank server only needs the connection string. **`/health`** answers `Healthy` (HTTP 200) when the database can be reached and `Unhealthy` (HTTP 503) when it cannot. It shows no other details and needs no login, so it can be used by monitoring.

To apply migrations by hand, for example from a build server:

```
dotnet ef database update --project src/PosAccounting.Infrastructure --startup-project src/PosAccounting.Web
```

## Migrations

| Migration | What it does |
|---|---|
| `InitialSchema` | All tables, keys, indexes and check constraints |
| `JournalIntegrityTriggers` | Triggers that make posted journal entries permanent and refuse unbalanced postings |
| `OperationsReturnsAndLandedCost` | Return credits on sales and purchases, landed unit cost on purchase lines |
| `DatabaseIntegrityHardening` | 16 extra check constraints, and a database-level lock on closed accounting periods |

All four apply cleanly to an empty database, and the model has no changes outside them (`dotnet ef migrations has-pending-model-changes` reports none).

## Tables

44 tables (including EF's `__EFMigrationsHistory`). Every table has a primary key. Money is stored as `decimal(18,2)`, costs as `decimal(18,4)` and quantities as `decimal(18,3)`. No column uses `float`, `real` or `money`.

| Area | Tables |
|---|---|
| Accounting | `Accounts` (chart of accounts), `FiscalYears`, `AccountingPeriods`, `JournalEntries`, `JournalEntryLines` |
| Catalog and stock | `Categories`, `Brands`, `Units`, `Warehouses`, `Products`, `Inventory` (quantity per product per warehouse), `StockMovements` (stock ledger), `StockAdjustments`, `StockAdjustmentItems` |
| Customers and suppliers | `Customers`, `Suppliers`, `Payments` (money received from customers and paid to suppliers) |
| Sales and POS | `Sales`, `SaleItems`, `SalesReturns`, `SalesReturnItems` |
| Purchases | `Purchases`, `PurchaseItems`, `PurchaseReturns`, `PurchaseReturnItems` |
| Expenses and payroll | `ExpenseCategories`, `Expenses`, `Employees`, `Attendance`, `Payroll`, `PayrollDetails` |
| Security | `Users`, `Roles`, `UserRoles`, `UserClaims`, `UserLogins`, `UserTokens`, `RoleClaims` (ASP.NET Core Identity), `Permissions`, `RolePermissions` |
| System | `BusinessSettings`, `DocumentSequences` (gap-free invoice and voucher numbers), `AuditLogs` |

Expenses and payroll post through the same journal gateway. See ARCHITECTURE.md for their entries.

## Accounting relationships

```mermaid
erDiagram
    FiscalYears ||--|{ AccountingPeriods : "has 12"
    Accounts ||--o{ Accounts : "parent of"
    JournalEntries ||--|{ JournalEntryLines : "has 2 or more"
    Accounts ||--o{ JournalEntryLines : "posted to"
    Customers |o--o{ JournalEntryLines : "AR lines tagged"
    Suppliers |o--o{ JournalEntryLines : "AP lines tagged"
    Employees |o--o{ JournalEntryLines : "salary lines tagged"
    JournalEntries |o--o| JournalEntries : "reverses"
    Sales }o--o| JournalEntries : "posts"
    SalesReturns }o--o| JournalEntries : "posts"
    Purchases }o--o| JournalEntries : "posts"
    PurchaseReturns }o--o| JournalEntries : "posts"
    Payments }o--o| JournalEntries : "posts"
    StockAdjustments }o--o| JournalEntries : "posts"
    Expenses }o--o| JournalEntries : "posts"
    Payroll }o--o| JournalEntries : "accrual and payment"
    Payments }o--|| Accounts : "cash or bank account"
    Expenses }o--|| ExpenseCategories : "category"
    ExpenseCategories }o--|| Accounts : "expense account"
```

* **Chart of accounts.** `Accounts.ParentId` builds the tree. Each account has a `Type` (Asset, Liability, Equity, Revenue, Expense), a `SubType` that places it on the statements (current or non-current, contra asset, capital, drawings and so on), and a `CashFlowCategory` (operating, investing, financing) for the Cash Flow Statement. Group accounts (`IsGroup`) only total their children and can't be posted to. `IsCashOrBank` marks the accounts that make up "cash" on the Cash Flow Statement. `SystemKey` identifies the accounts the software posts to automatically, so they can be renamed or renumbered safely.
* **Journal entries.** One header (`JournalEntries`) with two or more lines (`JournalEntryLines`). A line has either a debit or a credit, never both, never neither. `SourceType` and `SourceId` point back to the document that created the entry, and every business document stores its `JournalEntryId`, so you can go from a sale to its entry and back. Reversals link both ways (`ReversalOfId`, `ReversedById`).
* **Sub-ledgers.** Receivable lines carry `CustomerId`, payable lines carry `SupplierId` and salary lines carry `EmployeeId`. A customer's or supplier's balance is the sum of their tagged lines, so the sub-ledgers always add up to the control accounts.
* **Fiscal years and periods.** A fiscal year (July to June by default) has 12 monthly periods. Entries are matched to a period by date. A separate period column on the entry would only repeat the date and could drift out of step with it.
* **Delete rules.** Lines are deleted with their header (cascade), but the triggers below stop that for posted entries. Every other relationship is `NO ACTION`, so a customer, product or account that has history can't be deleted. The screens mark it inactive instead.

### Rules the database enforces itself

These hold even if someone edits the tables directly in SSMS:

| Rule | How |
|---|---|
| A posted entry can't be edited or deleted. Mistakes are corrected with a reversal. | Trigger `trg_JournalEntries_Protect` (errors 50001, 50002) and `trg_JournalEntryLines_Protect` (50004) |
| An entry can only be posted if its debits equal its credits and it has at least two lines | Same trigger (50003) |
| An entry can only be posted into an open period of an open fiscal year | Same trigger (50005). New in this change. Previously only the application checked this. |
| A line is a debit or a credit, and positive | `CK_JournalEntryLines_DebitOrCredit` |
| No account is its own parent, and no entry reverses itself | `CK_Accounts_NotOwnParent`, `CK_JournalEntries_NotSelfReversal` |
| Amounts, prices, quantities and credit limits are not negative, and you can't return more than was sold or received | 31 check constraints in total, for example `CK_SaleItems_Qty`, `CK_PurchaseItems_Qty`, `CK_Payroll_Totals` |
| Codes, barcodes, SKUs and document numbers are unique | 32 unique indexes |

The application adds one more rule: nothing can be posted to **Current Year Profit**, because that figure is calculated (see below), and posting to it would count the profit twice.

## How the statements are calculated

All statements read only **posted** lines (status Posted or Reversed. A reversed entry and its reversal cancel each other out). No figure is stored or typed in.

* **Trial Balance.** For each account up to the chosen date: sum of debits and sum of credits. Total debits must equal total credits.
* **Profit and Loss.** Revenue accounts (credit minus debit; Sales Returns reduce revenue) less cost of sales and expense accounts (debit minus credit), for any date range. Each line is grouped by `SubType`.
* **Balance Sheet** at a date:
  * Assets = asset accounts, debit minus credit. Accumulated depreciation (a contra asset) shows as a deduction. A cash or bank account with a credit balance moves to liabilities as **Bank overdraft**.
  * Liabilities = liability accounts, credit minus debit.
  * Equity = capital, plus retained earnings, minus drawings (each from its own account), **plus** profit not yet closed. That profit is all revenue minus all expenses up to the date. The part inside the current fiscal year is shown as **Current Year Profit**. Anything older that hasn't been closed to Retained Earnings yet is added to Retained Earnings.
  * Check: Assets = Liabilities + Equity. Because every posted entry balances, this always holds. The statement still checks it, and lists any account whose balance has the wrong sign so it can be investigated.
* **Cash Flow.** Movements on `IsCashOrBank` accounts, split by the `CashFlowCategory` of the account on the other side of each entry.

### Verified against real data

On the development database, after the milestone 2 walk-through (purchases, cash, card and credit sales, returns, payments and stock adjustments):

| | PKR |
|---|---|
| Assets | 57,486.84 |
| Liabilities | 38,802.44 |
| Equity: Owner's Capital | 15,000.00 |
| Equity: profit to date (revenue 21,300.00 less cost of goods sold and damages 17,615.60) | 3,684.40 |
| **Liabilities + Equity** | **57,486.84** |

Also checked on the same data:

* No unbalanced entries.
* No postings to group accounts.
* Every receivable and payable line is tagged to a customer or supplier.
* Receivable ledger 4,204.00 equals unpaid sales invoices 4,204.00.
* Payable ledger 35,316.39 equals unpaid purchases 35,316.39.
* Inventory ledger 40,039.99 equals stock on hand × average cost (40,039.9994).

## Outstanding points

1. **Bank balance below zero (decided).** Payments from a bank account may take it below zero, which is what the app does today. On the Balance Sheet, a bank or cash account with a credit balance is shown as **Bank overdraft** under current liabilities rather than as a negative asset. Cash in hand below zero is shown as **Cash overdrawn** with a warning under the statement, because physical cash can't really be negative and it usually means a missing receipt.
2. **Rounding on stock value.** Average cost is kept to 4 decimals and the books to 2, so stock × average cost can differ from the Inventory account by under one paisa per product. The Balance Sheet uses the Inventory account, and the reconciliation report will allow a difference of up to 0.01 per product.
3. **Depreciation.** The spec has no fixed-asset register, so depreciation is posted with a manual journal (Dr Depreciation Expense, Cr Accumulated Depreciation).
4. **Year-end closing.** Settings > Fiscal Years > Close year posts one closing entry on the last day that moves every revenue and expense balance to Retained Earnings, then locks the year. Earlier years must be closed first and no draft or pending journals may remain. The P&L leaves the closing entry out, so a closed year still shows its real profit.
