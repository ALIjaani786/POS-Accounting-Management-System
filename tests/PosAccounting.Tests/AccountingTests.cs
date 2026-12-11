using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Dashboard;
using PosAccounting.Application.Expenses;
using PosAccounting.Application.HR;
using PosAccounting.Application.Reports;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Tests;

/// <summary>
/// Financial statements, expenses, payroll, year-end closing and reports, checked against the
/// ledger they are built from. Uses its own database so ledger-wide totals are predictable.
/// </summary>
[Collection("acct")]
public class AccountingTests
{
    private readonly AccountingDatabaseFixture _fx;
    public AccountingTests(AccountingDatabaseFixture fx) => _fx = fx;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private sealed class Ctx : IAsyncDisposable
    {
        public required AsyncServiceScope Scope;
        public T Get<T>() where T : notnull => Scope.ServiceProvider.GetRequiredService<T>();
        public AppDbContext Db => Get<AppDbContext>();
        public IJournalPostingService Journals => Get<IJournalPostingService>();
        public IFinancialStatementService Statements => Get<IFinancialStatementService>();
        public ValueTask DisposeAsync() => Scope.DisposeAsync();

        public Task<int> Key(string key) => Journals.GetSystemAccountIdAsync(key);
        public Task<int> Code(string code) => Db.Accounts.Where(a => a.Code == code).Select(a => a.Id).SingleAsync();

        public async Task<decimal> Balance(int accountId)
            => await Db.JournalEntryLines.Where(l => l.AccountId == accountId && (l.JournalEntry!.Status == JournalStatus.Posted || l.JournalEntry.Status == JournalStatus.Reversed))
                .SumAsync(l => (decimal?)(l.Debit - l.Credit)) ?? 0;

        public Task<JournalEntry> Post(DateOnly date, string text, params JournalLineRequest[] lines)
            => Journals.PostAsync(new JournalEntryRequest(date, text, lines));
    }

    private Ctx New() => new() { Scope = _fx.NewScope() };

    [Fact]
    public async Task Statements_balance_and_profit_matches_revenue_less_expenses()
    {
        await using var c = New();
        var cash = await c.Key(SystemAccounts.Cash);
        var sales = await c.Key(SystemAccounts.SalesRevenue);
        var rent = await c.Code("5250");
        var plBefore = await c.Statements.ProfitAndLossAsync(Today, Today);

        await c.Post(Today, "Cash sales", new(cash, 5000, 0), new(sales, 0, 5000));
        await c.Post(Today, "Marketing", new(rent, 1200, 0), new(cash, 0, 1200));

        var pl = await c.Statements.ProfitAndLossAsync(Today, Today, Today.AddYears(-1), Today.AddYears(-1));
        Assert.Equal(5000m, pl.NetSales - plBefore.NetSales);
        Assert.Equal(3800m, pl.NetProfit - plBefore.NetProfit);
        Assert.Equal(0m, pl.ComparativeNetProfit ?? 0);

        var tb = await c.Statements.TrialBalanceAsync(Today);
        Assert.True(tb.IsBalanced);

        var bs = await c.Statements.BalanceSheetAsync(Today);
        Assert.True(bs.IsBalanced, $"Balance sheet out by {bs.Difference}");
        Assert.Equal(bs.TotalAssets, bs.TotalLiabilities + bs.TotalEquity);

        var cf = await c.Statements.CashFlowAsync(Today, Today);
        Assert.True(cf.Reconciles);
        Assert.Equal(cf.OpeningCash + cf.NetChange, cf.ClosingCash);
    }

    [Fact]
    public async Task Bank_with_a_credit_balance_is_shown_as_an_overdraft_liability()
    {
        await using var c = New();
        var bank = await c.Key(SystemAccounts.Bank);
        var rent = await c.Code("5250");
        var bankBal = await c.Balance(bank);
        await c.Post(Today, "Paid by bank into overdraft", new(rent, bankBal + 750, 0), new(bank, 0, bankBal + 750));

        var bs = await c.Statements.BalanceSheetAsync(Today);
        var line = Assert.Single(bs.Lines, l => l.Label.StartsWith("Bank overdraft"));
        Assert.Equal(750m, line.Amount);
        Assert.True(bs.IsBalanced);
        Assert.DoesNotContain(bs.Lines, l => l.AccountId == bank && !l.Label.StartsWith("Bank overdraft"));

        // put the bank back in funds for the other tests
        await c.Post(Today, "Owner deposit", new(bank, 750, 0), new(await c.Key(SystemAccounts.OwnersCapital), 0, 750));
    }

    [Fact]
    public async Task Ledger_shows_running_balance()
    {
        await using var c = New();
        var cash = await c.Key(SystemAccounts.Cash);
        var sales = await c.Key(SystemAccounts.SalesRevenue);
        await c.Post(Today, "L1", new(cash, 100, 0), new(sales, 0, 100));
        await c.Post(Today, "L2", new(cash, 40, 0), new(sales, 0, 40));

        var ledger = await c.Statements.LedgerAsync(cash, Today, Today);
        Assert.Equal(ledger.OpeningBalance + ledger.Lines.Sum(l => l.Debit - l.Credit), ledger.ClosingBalance);
        Assert.Equal(ledger.ClosingBalance, ledger.Lines[^1].Balance);
        Assert.Equal(await c.Balance(cash), ledger.ClosingBalance);
    }

    [Fact]
    public async Task Expense_posts_to_category_account_and_cancel_reverses_it()
    {
        await using var c = New();
        var svc = c.Get<IExpenseService>();
        var category = await c.Db.ExpenseCategories.Include(x => x.Account).FirstAsync();
        var cash = await c.Key(SystemAccounts.Cash);
        var before = await c.Balance(category.AccountId);

        var id = await svc.CreateAsync(new ExpenseRequest(Today, category.Id, "Electricity bill", 2500, cash), post: false);
        Assert.Equal(before, await c.Balance(category.AccountId));     // a draft touches nothing
        await svc.UpdateAsync(id, new ExpenseRequest(Today, category.Id, "Electricity bill", 2600, cash));
        await svc.PostAsync(id);
        Assert.Equal(before + 2600m, await c.Balance(category.AccountId));

        await svc.CancelAsync(id, "Duplicate");
        Assert.Equal(before, await c.Balance(category.AccountId));
        var expense = await c.Db.Expenses.AsNoTracking().SingleAsync(e => e.Id == id);
        Assert.Equal(ExpenseStatus.Cancelled, expense.Status);
        Assert.Equal(JournalStatus.Reversed, await c.Db.JournalEntries.Where(j => j.Id == expense.JournalEntryId).Select(j => j.Status).SingleAsync());
    }

    [Fact]
    public async Task Expense_must_be_paid_from_cash_or_bank()
    {
        await using var c = New();
        var category = await c.Db.ExpenseCategories.FirstAsync();
        var sales = await c.Key(SystemAccounts.SalesRevenue);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            c.Get<IExpenseService>().CreateAsync(new ExpenseRequest(Today, category.Id, "Bad", 10, sales), post: true));
    }

    [Fact]
    public async Task Payroll_prorates_absences_posts_and_pays()
    {
        await using var c = New();
        var month = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-1);
        var emp = new Employee
        {
            Code = "E" + Guid.NewGuid().ToString("N")[..6],
            FullName = "Test Employee",
            JoinDate = month.AddYears(-1),
            BasicSalary = 30000,
            Allowances = 3000,
            FixedDeductions = 1000,
            OvertimeRatePerHour = 200
        };
        c.Db.Employees.Add(emp);
        await c.Db.SaveChangesAsync();
        c.Db.Attendance.AddRange(
            new Attendance { EmployeeId = emp.Id, Date = month.AddDays(1), Status = AttendanceStatus.Absent },
            new Attendance { EmployeeId = emp.Id, Date = month.AddDays(2), Status = AttendanceStatus.Absent },
            new Attendance { EmployeeId = emp.Id, Date = month.AddDays(3), Status = AttendanceStatus.Absent },
            new Attendance { EmployeeId = emp.Id, Date = month.AddDays(4), Status = AttendanceStatus.HalfDay },
            new Attendance { EmployeeId = emp.Id, Date = month.AddDays(5), Status = AttendanceStatus.Present, OvertimeHours = 5 });
        await c.Db.SaveChangesAsync();

        var svc = c.Get<IPayrollService>();
        var runId = await svc.GenerateAsync(month.Year, month.Month);
        var days = month.AddMonths(1).AddDays(-1).Day;
        var d = await c.Db.PayrollDetails.AsNoTracking().SingleAsync(x => x.PayrollRunId == runId && x.EmployeeId == emp.Id);
        Assert.Equal(Math.Round(30000m / days * (days - 3.5m), 2), d.BasicSalary);
        Assert.Equal(1000m, d.OvertimeAmount);
        Assert.Equal(d.BasicSalary + 3000m + 1000m, d.GrossPay);
        Assert.Equal(d.GrossPay - 1000m, d.NetPay);

        var expense = await c.Key(SystemAccounts.SalaryExpense);
        var payable = await c.Key(SystemAccounts.SalariesPayable);
        var bank = await c.Key(SystemAccounts.Bank);
        var expBefore = await c.Balance(expense);
        var payBefore = await c.Balance(payable);
        await c.Post(Today, "Fund bank for payroll", new(bank, d.NetPay, 0), new(await c.Key(SystemAccounts.OwnersCapital), 0, d.NetPay));

        await svc.ProcessAsync(runId);
        Assert.Equal(expBefore + d.GrossPay, await c.Balance(expense));
        Assert.Equal(payBefore - d.NetPay, await c.Balance(payable));
        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.DeleteDraftAsync(runId));

        await svc.PayAsync(runId, bank, Today);
        Assert.Equal(payBefore, await c.Balance(payable));
        var run = await c.Db.PayrollRuns.AsNoTracking().SingleAsync(r => r.Id == runId);
        Assert.Equal(PayrollStatus.Paid, run.Status);
        Assert.Equal(0m, await c.Db.JournalEntryLines.Where(l => l.AccountId == payable && l.EmployeeId == emp.Id).SumAsync(l => l.Debit - l.Credit));
        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.GenerateAsync(month.Year, month.Month));
    }

    [Fact]
    public async Task Closing_a_year_moves_profit_to_retained_earnings_and_locks_it()
    {
        await using var c = New();
        var init = c.Get<DbInitializer>();
        // a fiscal year that ended before the current one
        var current = await c.Db.FiscalYears.AsNoTracking().SingleAsync(f => f.StartDate <= Today && f.EndDate >= Today);
        var lastDay = current.StartDate.AddDays(-1);
        await init.SeedFiscalYearAsync(lastDay);
        var year = await c.Db.FiscalYears.AsNoTracking().SingleAsync(f => f.StartDate <= lastDay && f.EndDate >= lastDay);

        var cash = await c.Key(SystemAccounts.Cash);
        var sales = await c.Key(SystemAccounts.SalesRevenue);
        var retained = await c.Key(SystemAccounts.RetainedEarnings);
        var marketing = await c.Code("5250");
        await c.Post(lastDay, "Old sales", new(cash, 9000, 0), new(sales, 0, 9000));
        await c.Post(lastDay, "Old marketing", new(marketing, 2000, 0), new(cash, 0, 2000));

        var bsBefore = await c.Statements.BalanceSheetAsync(Today);
        var retainedBefore = await c.Balance(retained);

        await c.Statements.CloseFiscalYearAsync(year.Id);

        Assert.Equal(retainedBefore - 7000m, await c.Balance(retained));   // credit 7,000
        Assert.True(await c.Db.FiscalYears.Where(f => f.Id == year.Id).Select(f => f.IsClosed).SingleAsync());
        var pl = await c.Statements.ProfitAndLossAsync(year.StartDate, year.EndDate);
        Assert.Equal(7000m, pl.NetProfit);                                // closing entry excluded from the P&L
        var bsAfter = await c.Statements.BalanceSheetAsync(Today);
        Assert.True(bsAfter.IsBalanced);
        Assert.Equal(bsBefore.TotalEquity, bsAfter.TotalEquity);
        await Assert.ThrowsAnyAsync<Exception>(() => c.Post(lastDay, "Too late", new(cash, 1, 0), new(sales, 0, 1)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => c.Statements.CloseFiscalYearAsync(year.Id));
    }

    [Fact]
    public async Task Every_report_runs()
    {
        await using var c = New();
        var reports = c.Get<IReportService>();
        Assert.True(reports.Definitions.Count >= 15);
        foreach (var def in reports.Definitions)
        {
            var table = await reports.RunAsync(def.Key, new ReportFilter(Today.AddDays(-30), Today));
            Assert.False(string.IsNullOrWhiteSpace(table.Title));
            Assert.NotEmpty(table.Columns);
            Assert.All(table.Rows, r => Assert.Equal(table.Columns.Count, r.Cells.Count));
        }
        await Assert.ThrowsAnyAsync<Exception>(() => reports.RunAsync("no-such-report", new ReportFilter(Today, Today)));
    }

    [Fact]
    public async Task Dashboard_charts_cover_twelve_months_and_thirty_days()
    {
        await using var c = New();
        var charts = await c.Get<IDashboardService>().GetChartsAsync(Today);
        Assert.Equal(12, charts.Months.Count);
        Assert.Equal(30, charts.Days.Count);
        Assert.NotNull(charts.SalesByCategory);
        Assert.NotNull(charts.TopProducts);
    }
}
