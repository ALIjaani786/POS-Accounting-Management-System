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

## Manual checks for milestone 1

1. Sign in as `admin@pos.local`. The dashboard shows 12 figures, all zero on a new database.
2. **User Management:** create a user with the Cashier role. Sign in as them in a private window: only Dashboard appears in the menu, and `/Users` shows "Access denied".
3. **Roles & Permissions:** give Cashier the "View chart of accounts" permission and save. Within a minute the cashier sees Chart of Accounts.
4. **Chart of Accounts:** add a bank account under Current Assets with "Cash or bank account" switched on. Try to delete Cash in Hand: it is refused because it is a system account.
5. **Fiscal Years:** close the current month, reopen it.
6. **Audit Log:** every action above is listed with your name and IP address.
