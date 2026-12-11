# Architecture

## Layers

| Project | Responsibility |
|---|---|
| `PosAccounting.Domain` | Plain C# entities (`Account`, `JournalEntry`, `Sale`, `Product` ...) and enums. `BusinessRuleException` for rule violations that are safe to show to users. |
| `PosAccounting.Application` | Contracts the UI depends on: `IJournalPostingService`, `IDashboardService`, `IDocumentNumberService`, `ICurrentUserService`; the permission catalogue (`Permissions`), the built-in roles (`AppRoles`) and the system account keys (`SystemAccounts`). |
| `PosAccounting.Infrastructure` | `AppDbContext` and its model configuration, EF Core migrations, ASP.NET Core Identity, the service implementations, and `DbInitializer` (migrations plus seed data). |
| `PosAccounting.Web` | MVC controllers and Razor views, cookie authentication, permission-based authorisation, and the Bootstrap layout. |

## Double-entry accounting

### The single posting gateway

Every module writes to the general ledger only through `IJournalPostingService` (`JournalPostingService`). It enforces these rules for every entry, automatic or manual:

* At least two lines.
* Each line has either a debit or a credit, never both, never negative, never zero.
* Amounts are rounded to 2 decimals, then total debits must equal total credits.
* Every account exists, is active and is a posting account, not a group (header) account.
* The entry date falls in an open accounting period of an open fiscal year.

Automatic entries (sales, purchases, expenses, payroll) call `PostAsync`. Manual journals go through `CreateDraftAsync` → `SubmitForApprovalAsync` → `ApproveAndPostAsync` (or `RejectAsync`), and drafts can be edited with `UpdateDraftAsync`.

If the caller has already opened a database transaction, for example the POS saving a sale, its items, its payment and its stock movements, the posting joins that transaction, so either everything is saved or nothing is. Otherwise the service opens its own.

### Posted entries are permanent

Once posted, an entry cannot be edited or deleted. Mistakes are corrected with `ReverseAsync`, which posts a mirror-image entry and marks the original as Reversed. This is enforced in two places:

1. **Application:** `AppDbContext.SaveChangesAsync` refuses any change to a posted entry or its lines, except the Posted → Reversed status change.
2. **Database:** two triggers (migration `JournalIntegrityTriggers`) refuse the same changes even if someone edits the tables directly in SSMS:
   * `trg_JournalEntries_Protect` blocks deleting or editing posted entries, and refuses the change to Posted unless the entry has at least two lines and its debits equal its credits.
   * `trg_JournalEntryLines_Protect` blocks inserting, updating or deleting lines of a posted entry.

   A check constraint on `JournalEntryLines` also requires each line to be a positive debit or a positive credit.

### Balances are always calculated

No account, customer or supplier balance is stored. Balances are always summed from posted journal lines (status Posted or Reversed, since a reversed entry and its reversal cancel each other out). Journal lines can carry a `CustomerId`, `SupplierId` or `EmployeeId`, so customer and supplier balances reconcile exactly to the Accounts Receivable and Accounts Payable control accounts.

### Chart of accounts

The seeded chart has the five classes (Assets, Liabilities, Equity, Revenue, Expenses) and the accounts from the specification. Each account has:

* **Type:** decides the normal balance (assets and expenses are debit-normal).
* **Classification (SubType):** decides where it appears on the Balance Sheet or P&L (current asset, non-current liability, contra revenue, cost of sales ...).
* **Cash flow section:** Operating, Investing or Financing, used by the Cash Flow Statement.
* **System key:** a stable key such as `CASH`, `AR` or `SALES` that automatic postings use. Administrators can rename or renumber system accounts, but not delete them or change their type.

## Inventory valuation

Inventory uses the **weighted average cost** method, implemented in `InventoryService`:

* **Receipts** (purchases, adjustments in, opening stock, restocked sales returns) recalculate the product's average: (existing value + incoming value) / (existing quantity + incoming quantity).
* **Issues** (sales, adjustments out, damages) leave at the current average cost, which becomes the sale's cost of goods sold.
* **Purchase returns** leave at the landed cost they came in at, and the average is recalculated for what remains.
* **Transfers** move quantity between warehouses at the average cost and do not change value, so they post no journal.

Every change appends a row to the `StockMovements` ledger with the quantity and average cost after the movement, and updates the `Inventory` table (quantity per product per warehouse). The product's stock rows are locked (`UPDLOCK`) for the length of the transaction, so two tills selling the same item can't read the same quantity. Selling below zero is refused unless "Allow selling below zero stock" is on in Settings.

**Landed cost:** a purchase's invoice discount and shipping are spread over its lines in proportion to their value, so they become part of each product's stock cost.

## Business documents and their journal entries

Each document is saved, stock is moved, payments are recorded and one journal entry is posted, all in a single database transaction.

| Document | Journal entry |
|---|---|
| Sale | Dr Cash / Bank (paid), Dr Accounts Receivable (unpaid, tagged to the customer); Cr Sales Revenue (net of discounts), Cr Sales Tax Payable; Dr Cost of Goods Sold, Cr Inventory |
| Sales return | Dr Sales Returns, Dr Sales Tax Payable; Cr Accounts Receivable (amount credited against the invoice) and/or Cr Cash / Bank (refund); Dr Inventory, Cr Cost of Goods Sold for restocked items |
| Customer payment | Dr Cash / Bank; Cr Accounts Receivable (tagged) |
| Purchase received | Dr Inventory (landed cost), Dr Sales Tax Recoverable; Cr Accounts Payable (tagged to the supplier) |
| Supplier payment | Dr Accounts Payable (tagged); Cr Cash / Bank |
| Purchase return | Dr Accounts Payable (credited) and/or Dr Cash / Bank (refund); Cr Inventory, Cr Sales Tax Recoverable |
| Adjustment in / opening stock | Dr Inventory; Cr Inventory Adjustments / Owner's Capital |
| Adjustment out / damaged | Dr Inventory Adjustments and Damages; Cr Inventory |
| Expense | Dr the category's expense account; Cr Cash / Bank. Cancelling a posted expense posts a reversal |
| Payroll processed | Dr Salary Expense (gross, per employee); Cr Outstanding Salaries (net, tagged to the employee); Cr Payroll Deductions Payable |
| Payroll paid | Dr Outstanding Salaries (tagged); Cr Cash / Bank |
| Year-end closing | Dr each revenue account, Cr each expense account; the difference to Retained Earnings |

**Payroll:** basic salary is paid per calendar day. Days before joining, after leaving and days marked Absent are unpaid, and a half day counts as half. Allowances follow days employed, overtime is attendance hours × the employee's hourly rate, and deductions start at the employee's fixed deductions and can be edited until the payroll is processed. Processing locks that month's attendance.

## Financial statements

All four statements are calculated from posted journal lines (`FinancialStatementService`), never stored:

* **Trial Balance:** every account's debit or credit balance at a date. Totals must match.
* **Profit and Loss:** net sales, cost of sales, gross profit, operating expenses, operating profit, other income and expenses, tax, net profit. Compare with the previous period or the same period last year.
* **Balance Sheet:** current and non-current assets, liabilities, equity plus current year profit. It checks assets = liabilities + equity and lists diagnostics (unusual balances, overdrawn cash) under the statement.
* **Cash Flow:** direct method. Each cash movement is classed as operating, investing or financing by the account on the other side (its cash flow category). Opening cash + net change must equal closing cash.

Every account line links to the general ledger for that account and period, and every ledger line links to its journal entry and source document.

## Reports and export

`ReportService` builds 16 reports (sales by day, product, category, customer and cashier, returns, purchase register, purchases by supplier, stock valuation, low stock, stock movements, receivable and payable ageing, expenses by category, payroll summary, tax summary) as a neutral `ReportTable`. `ReportExporter` turns any `ReportTable`, including the four statements, into PDF (QuestPDF), Excel (ClosedXML, with SUM formulas for totals) or CSV (UTF-8 for Excel).

**Returns and unpaid balances:** a return first reduces whatever is still owed on that invoice or purchase, and only the rest is refunded in cash or to the bank. This stops a customer being refunded cash for goods they never paid for.

**Credit rules:** a sale can leave an unpaid balance only for a registered customer, and only up to their credit limit (current balance plus this sale). Walk-in sales must be paid in full.

## Security

* ASP.NET Core Identity with PBKDF2 password hashing, an 8-character minimum with mixed character classes, and a 15-minute lockout after 5 failed attempts.
* Every page requires sign-in. Modules add `[HasPermission(...)]`, which checks the user's roles against the `RolePermissions` table. Administrators always pass.
* Role and active-status changes reach signed-in users within a minute (security stamp validation).
* Anti-forgery tokens on every form post, `HttpOnly` and `SameSite=Strict` cookies, and security headers.
* EF Core parameterises every query, and the one raw SQL command (document numbering) uses parameters, so user input never reaches SQL as text.
* Every insert, update and delete, and every sign-in, sign-out and failed sign-in, is written to `AuditLogs` with the user, time, IP address and changed values.

## Document numbers

`DocumentNumberService` allocates numbers such as `INV-000123` with one atomic `UPDATE ... OUTPUT` on `DocumentSequences`, so concurrent cashiers never get the same number.
