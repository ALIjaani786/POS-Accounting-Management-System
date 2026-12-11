# Testing

## Automated tests

`tests/PosAccounting.Tests` holds integration tests that run against a real SQL Server. Each run creates a database named `PosAccountingTest_<random>`, applies every migration (so the triggers and constraints are tested too), seeds it, and drops it at the end.

```powershell
$env:POS_TEST_SQL = "Server=localhost\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True"
dotnet test
```

### Milestone 1 coverage (21 tests)

| Area | What is checked |
|---|---|
| Posting rules | Balanced entries post with their lines; unbalanced, single-line, negative, empty and debit-and-credit lines are rejected; group accounts are rejected; dates outside an open period are rejected |
| Immutability | Posted entries and their lines cannot be edited or deleted through EF Core; the database triggers block the same changes made with raw SQL; the database refuses to post an unbalanced entry |
| Reversals | A reversal mirrors the original, nets every account to zero, links both entries and cannot be repeated |
| Approval workflow | Draft → edit → submit → reject → resubmit → approve and post; posted entries can no longer be edited |
| Transactions | A failure inside a business transaction rolls back every posting in it |
| Numbering | 25 concurrent requests get 25 unique invoice numbers |
| Dashboard | Receivables, cash, revenue, gross profit and net profit move by exactly the posted amounts |
| Seed data | Every system account exists once and is postable; child accounts share their parent's type; the five roles have their default permissions; the seeder is idempotent; the fiscal year has 12 periods |

### Milestone 2 coverage (14 more tests, 35 in total)

The operations tests run in their own database, so the ledger-wide checks only see entries created by the real services.

| Area | What is checked |
|---|---|
| Purchases | Receiving adds stock and recalculates weighted average cost (10 @ 100 + 30 @ 120 = 115); input tax and payable are posted; invoice discount and shipping are spread into landed cost; orders do not touch stock until received; received orders cannot be received again or cancelled |
| Sales | Stock is deducted; revenue, tax and cost of goods sold are posted; change is calculated; tax-inclusive prices split correctly (118 incl. 18% = 100 + 18); split cash and card payments go to the right accounts; the unpaid part goes to the customer's account and can be paid later |
| Credit and stock rules | Walk-in sales cannot leave a balance; credit limits are enforced; overselling is refused; failed sales leave nothing behind |
| Returns | Sales returns restock, refund and reverse cost; a return cannot exceed what was sold; on a credit sale, the return reduces the balance before any cash refund; purchase returns credit the supplier |
| Payments | Supplier payments cannot exceed what is owed and settle purchases oldest first |
| Adjustments | Opening stock, damages and transfers update stock per warehouse and post the right value |
| Reconciliation | The Inventory account equals quantity × average cost; customer and supplier balances add up to the Receivable and Payable control accounts; total debits equal total credits |

### Database review (8 more tests, 64 test cases in total)

`DatabaseSchemaTests` checks the database itself rather than the services:

| What is checked |
|---|
| The database is reachable and every migration has been applied |
| All 43 expected tables exist and each has a primary key |
| 20 key foreign keys exist, covering journal lines, accounts, periods, sales, purchases, expenses, payroll and stock |
| No money column uses `float`, `real` or `money` |
| Writing a balanced entry straight into the tables and posting it into a closed period is refused by the database (error 50005) |
| Check constraints reject a negative credit limit, a tax rate over 100% and an account that is its own parent |

`JournalPostingTests` also checks that nothing can be posted to Current Year Profit.

To check connectivity on a running app, open `/health`. It returns `Healthy` when SQL Server is reachable and `Unhealthy` (HTTP 503) when it is not.

## Manual checks for milestone 2

1. **Products:** create a product with a barcode and an opening stock of 10. The Inventory screen shows it, and the Chart of Accounts shows Inventory and Owner's Capital increased by the same value.
2. **Purchases:** create a supplier and a purchase with tax, an invoice discount and shipping, with "Goods received now" ticked. Stock goes up, the product's average cost changes, and the supplier's balance equals the purchase total.
3. **POS:** scan the barcode, add a discount, and pay part in cash and part by card. Print the receipt.
4. **Credit sale:** create a customer with a credit limit, sell to them leaving a balance, then receive payment from their page.
5. **Returns:** return one item from a sale and one from a purchase. Check stock, the customer's or supplier's balance, and the refund.
6. **Reconciliation:** the totals at the bottom of the Customers and Suppliers lists equal the Accounts Receivable and Accounts Payable balances in the Chart of Accounts.

## Manual checks for milestone 1

1. Sign in as `admin@pos.local`. The dashboard shows 12 figures, all zero on a new database.
2. **User Management:** create a user with the Cashier role. Sign in as them in a private window: only Dashboard appears in the menu, and `/Users` shows "Access denied".
3. **Roles & Permissions:** give Cashier the "View chart of accounts" permission and save. Within a minute the cashier sees Chart of Accounts.
4. **Chart of Accounts:** add a bank account under Current Assets with "Cash or bank account" switched on. Try to delete Cash in Hand: it is refused because it is a system account.
5. **Fiscal Years:** close the current month, reopen it.
6. **Audit Log:** every action above is listed with your name and IP address.
