using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Common;
using PosAccounting.Application.Dashboard;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Tests;

[Collection("db")]
public class JournalPostingTests
{
    private readonly DatabaseFixture _fx;
    public JournalPostingTests(DatabaseFixture fx) => _fx = fx;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private async Task<(IJournalPostingService svc, AppDbContext db, AsyncServiceScope scope)> Resolve()
    {
        var scope = _fx.NewScope();
        return (scope.ServiceProvider.GetRequiredService<IJournalPostingService>(),
                scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope);
    }

    private static async Task<int> Acc(IJournalPostingService s, string key) => await s.GetSystemAccountIdAsync(key);

    private static async Task<JournalEntryRequest> CashSale(IJournalPostingService s, decimal amount, string description = "Cash sale")
        => new(Today, description, new[]
        {
            new JournalLineRequest(await Acc(s, SystemAccounts.Cash), amount, 0),
            new JournalLineRequest(await Acc(s, SystemAccounts.SalesRevenue), 0, amount),
        }, JournalSourceType.Sale);

    [Fact]
    public async Task Balanced_entry_is_posted_with_its_lines()
    {
        var (svc, db, scope) = await Resolve();
        await using var _ = scope;

        var entry = await svc.PostAsync(await CashSale(svc, 1500m));

        var saved = await db.JournalEntries.AsNoTracking().Include(j => j.Lines).SingleAsync(j => j.Id == entry.Id);
        Assert.Equal(JournalStatus.Posted, saved.Status);
        Assert.StartsWith("JV-", saved.EntryNumber);
        Assert.Equal(2, saved.Lines.Count);
        Assert.Equal(saved.Lines.Sum(l => l.Debit), saved.Lines.Sum(l => l.Credit));
        Assert.Equal("tester", saved.PostedBy);
    }

    [Fact]
    public async Task Unbalanced_entry_is_rejected()
    {
        var (svc, _, scope) = await Resolve();
        await using var __ = scope;
        var req = new JournalEntryRequest(Today, "Bad", new[]
        {
            new JournalLineRequest(await Acc(svc, SystemAccounts.Cash), 100, 0),
            new JournalLineRequest(await Acc(svc, SystemAccounts.SalesRevenue), 0, 99.99m),
        });
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.PostAsync(req));
        Assert.Contains("not balanced", ex.Message);
    }

    [Theory]
    [InlineData(100, 100)]   // debit and credit on one line
    [InlineData(-5, 0)]      // negative
    [InlineData(0, 0)]       // empty line
    public async Task Invalid_lines_are_rejected(decimal debit, decimal credit)
    {
        var (svc, _, scope) = await Resolve();
        await using var __ = scope;
        var cash = await Acc(svc, SystemAccounts.Cash);
        var sales = await Acc(svc, SystemAccounts.SalesRevenue);
        var req = new JournalEntryRequest(Today, "Bad line", new[]
        {
            new JournalLineRequest(cash, debit, credit),
            new JournalLineRequest(sales, 0, 100),
            new JournalLineRequest(cash, 100, 0),
        });
        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.PostAsync(req));
    }

    [Fact]
    public async Task Single_line_entry_is_rejected()
    {
        var (svc, _, scope) = await Resolve();
        await using var __ = scope;
        var req = new JournalEntryRequest(Today, "One line", new[] { new JournalLineRequest(await Acc(svc, SystemAccounts.Cash), 0, 0) });
        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.PostAsync(req));
    }

    [Fact]
    public async Task Posting_to_a_group_account_is_rejected()
    {
        var (svc, db, scope) = await Resolve();
        await using var __ = scope;
        var group = await db.Accounts.Where(a => a.Code == "1100").Select(a => a.Id).SingleAsync();
        var req = new JournalEntryRequest(Today, "Group", new[]
        {
            new JournalLineRequest(group, 10, 0),
            new JournalLineRequest(await Acc(svc, SystemAccounts.SalesRevenue), 0, 10),
        });
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.PostAsync(req));
        Assert.Contains("group account", ex.Message);
    }

    [Fact]
    public async Task Current_year_profit_cannot_be_posted_to()
    {
        var (svc, db, scope) = await Resolve();
        await using var __ = scope;
        var req = new JournalEntryRequest(Today, "Profit", new[]
        {
            new JournalLineRequest(await Acc(svc, SystemAccounts.Cash), 10, 0),
            new JournalLineRequest(await Acc(svc, SystemAccounts.CurrentYearProfit), 0, 10),
        });
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.PostAsync(req));
        Assert.Contains("cannot be posted to", ex.Message);
    }

    [Fact]
    public async Task Posting_outside_an_open_period_is_rejected()
    {
        var (svc, db, scope) = await Resolve();
        await using var __ = scope;

        var noPeriod = (await CashSale(svc, 10)) with { EntryDate = new DateOnly(1999, 1, 1) };
        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.PostAsync(noPeriod));
        Assert.Contains("No accounting period", ex.Message);

        // Close a period, try to post into it, then reopen it for the other tests.
        var period = await db.AccountingPeriods.OrderBy(p => p.StartDate).FirstAsync();
        period.IsClosed = true;
        await db.SaveChangesAsync();
        try
        {
            var closed = (await CashSale(svc, 10)) with { EntryDate = period.StartDate };
            var ex2 = await Assert.ThrowsAsync<BusinessRuleException>(() => svc.PostAsync(closed));
            Assert.Contains("closed", ex2.Message);
        }
        finally
        {
            period.IsClosed = false;
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Posted_entry_cannot_be_edited_or_deleted_through_the_application()
    {
        var (svc, db, scope) = await Resolve();
        await using var __ = scope;
        var entry = await svc.PostAsync(await CashSale(svc, 200));

        var tracked = await db.JournalEntries.Include(j => j.Lines).SingleAsync(j => j.Id == entry.Id);
        tracked.Description = "Changed";
        await Assert.ThrowsAsync<BusinessRuleException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        tracked = await db.JournalEntries.Include(j => j.Lines).SingleAsync(j => j.Id == entry.Id);
        tracked.Lines.First().Debit = 1;
        await Assert.ThrowsAsync<BusinessRuleException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        tracked = await db.JournalEntries.SingleAsync(j => j.Id == entry.Id);
        db.JournalEntries.Remove(tracked);
        await Assert.ThrowsAsync<BusinessRuleException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Database_triggers_protect_posted_entries_even_from_raw_sql()
    {
        var (svc, _, scope) = await Resolve();
        await using var __ = scope;
        var entry = await svc.PostAsync(await CashSale(svc, 300));

        await using var conn = new SqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        async Task<SqlException> Fails(string sql)
        {
            await using var cmd = new SqlCommand(sql, conn);
            return await Assert.ThrowsAsync<SqlException>(() => cmd.ExecuteNonQueryAsync());
        }

        Assert.Equal(50004, (await Fails($"UPDATE JournalEntryLines SET Debit = Debit + 1 WHERE JournalEntryId = {entry.Id} AND Debit > 0")).Number);
        Assert.Equal(50004, (await Fails($"DELETE FROM JournalEntryLines WHERE JournalEntryId = {entry.Id}")).Number);
        Assert.Equal(50002, (await Fails($"UPDATE JournalEntries SET EntryDate = DATEADD(day, -1, EntryDate) WHERE Id = {entry.Id}")).Number);
        Assert.Equal(50001, (await Fails($"DELETE FROM JournalEntries WHERE Id = {entry.Id}")).Number);
    }

    [Fact]
    public async Task Database_refuses_to_post_an_unbalanced_entry()
    {
        var (svc, db, scope) = await Resolve();
        await using var __ = scope;
        // A balanced draft, then tamper with a line at the database level and try to post directly.
        var draft = await svc.CreateDraftAsync(await CashSale(svc, 50));
        await using var conn = new SqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        await new SqlCommand($"UPDATE JournalEntryLines SET Credit = 49 WHERE JournalEntryId = {draft.Id} AND Credit > 0", conn).ExecuteNonQueryAsync();
        var ex = await Assert.ThrowsAsync<SqlException>(() =>
            new SqlCommand($"UPDATE JournalEntries SET Status = 3 WHERE Id = {draft.Id}", conn).ExecuteNonQueryAsync());
        Assert.Equal(50003, ex.Number);
    }

    [Fact]
    public async Task Reversal_cancels_the_original_and_cannot_be_repeated()
    {
        var (svc, db, scope) = await Resolve();
        await using var __ = scope;
        var original = await svc.PostAsync(await CashSale(svc, 750));

        var reversal = await svc.ReverseAsync(original.Id, Today, "Entered twice");

        var both = await db.JournalEntries.AsNoTracking().Include(j => j.Lines)
            .Where(j => j.Id == original.Id || j.Id == reversal.Id).ToListAsync();
        var o = both.Single(j => j.Id == original.Id);
        var r = both.Single(j => j.Id == reversal.Id);
        Assert.Equal(JournalStatus.Reversed, o.Status);
        Assert.Equal(r.Id, o.ReversedById);
        Assert.Equal(JournalStatus.Posted, r.Status);
        Assert.Equal(o.Id, r.ReversalOfId);
        Assert.Equal(JournalSourceType.Reversal, r.SourceType);

        // Net effect on every account is zero.
        var net = both.SelectMany(j => j.Lines).GroupBy(l => l.AccountId).Select(g => g.Sum(l => l.Debit - l.Credit));
        Assert.All(net, n => Assert.Equal(0m, n));

        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.ReverseAsync(original.Id, Today, "again"));
    }

    [Fact]
    public async Task Manual_journal_goes_through_draft_approval_and_posting()
    {
        var (svc, db, scope) = await Resolve();
        await using var __ = scope;
        var capital = await Acc(svc, SystemAccounts.OwnersCapital);
        var bank = await Acc(svc, SystemAccounts.Bank);

        var draft = await svc.CreateDraftAsync(new JournalEntryRequest(Today, "Owner investment",
            new[] { new JournalLineRequest(bank, 100000, 0), new JournalLineRequest(capital, 0, 100000) }));
        Assert.Equal(JournalStatus.Draft, draft.Status);

        // Drafts can be edited.
        await svc.UpdateDraftAsync(draft.Id, new JournalEntryRequest(Today, "Owner investment (corrected)",
            new[] { new JournalLineRequest(bank, 120000, 0), new JournalLineRequest(capital, 0, 120000) }));

        await svc.SubmitForApprovalAsync(draft.Id);
        await svc.RejectAsync(draft.Id, "Wrong amount");
        Assert.Equal(JournalStatus.Rejected, (await db.JournalEntries.AsNoTracking().SingleAsync(j => j.Id == draft.Id)).Status);

        await svc.SubmitForApprovalAsync(draft.Id);
        var posted = await svc.ApproveAndPostAsync(draft.Id);
        Assert.Equal(JournalStatus.Posted, posted.Status);
        Assert.Equal("tester", posted.ApprovedBy);

        await Assert.ThrowsAsync<BusinessRuleException>(() => svc.UpdateDraftAsync(draft.Id,
            new JournalEntryRequest(Today, "too late", new[] { new JournalLineRequest(bank, 1, 0), new JournalLineRequest(capital, 0, 1) })));
    }

    [Fact]
    public async Task Failed_posting_inside_a_business_transaction_rolls_everything_back()
    {
        var (svc, db, scope) = await Resolve();
        await using var __ = scope;
        var before = await db.JournalEntries.CountAsync();

        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await svc.PostAsync(await CashSale(svc, 10));  // succeeds inside the outer transaction
            var bad = (await CashSale(svc, 10)) with
            {
                Lines = new[] { new JournalLineRequest(await Acc(svc, SystemAccounts.Cash), 10, 0),
                                                                      new JournalLineRequest(await Acc(svc, SystemAccounts.SalesRevenue), 0, 9) }
            };
            await Assert.ThrowsAsync<BusinessRuleException>(() => svc.PostAsync(bad));
            await tx.RollbackAsync();
        }
        db.ChangeTracker.Clear();
        Assert.Equal(before, await db.JournalEntries.CountAsync());
    }

    [Fact]
    public async Task Document_numbers_are_unique_under_concurrency()
    {
        var tasks = Enumerable.Range(0, 25).Select(async _ =>
        {
            await using var scope = _fx.NewScope();
            return await scope.ServiceProvider.GetRequiredService<IDocumentNumberService>().NextAsync(DocumentKeys.Sale);
        });
        var numbers = await Task.WhenAll(tasks);
        Assert.Equal(numbers.Length, numbers.Distinct().Count());
        Assert.All(numbers, n => Assert.Matches(@"^INV-\d{6}$", n));
    }

    [Fact]
    public async Task Dashboard_reads_balances_from_the_ledger()
    {
        var (svc, _, scope) = await Resolve();
        await using var __ = scope;
        var dash = scope.ServiceProvider.GetRequiredService<IDashboardService>();
        var before = await dash.GetStatsAsync(Today);

        // Credit sale of 1,000 costing 600, and a cash expense of 150.
        var ar = await Acc(svc, SystemAccounts.AccountsReceivable);
        await svc.PostAsync(new JournalEntryRequest(Today, "Credit sale", new[]
        {
            new JournalLineRequest(ar, 1000, 0),
            new JournalLineRequest(await Acc(svc, SystemAccounts.SalesRevenue), 0, 1000),
            new JournalLineRequest(await Acc(svc, SystemAccounts.CostOfGoodsSold), 600, 0),
            new JournalLineRequest(await Acc(svc, SystemAccounts.Inventory), 0, 600),
        }, JournalSourceType.Sale));
        var rent = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Accounts.Where(a => a.Code == "5220").Select(a => a.Id).SingleAsync();
        await svc.PostAsync(new JournalEntryRequest(Today, "Rent", new[]
        {
            new JournalLineRequest(rent, 150, 0),
            new JournalLineRequest(await Acc(svc, SystemAccounts.Cash), 0, 150),
        }, JournalSourceType.Expense));

        var after = await dash.GetStatsAsync(Today);
        Assert.Equal(1000m, after.AccountsReceivable - before.AccountsReceivable);
        Assert.Equal(-150m, after.CashInHand - before.CashInHand);
        Assert.Equal(1000m, after.TotalRevenue - before.TotalRevenue);
        Assert.Equal(400m, after.GrossProfit - before.GrossProfit);
        Assert.Equal(250m, after.NetProfit - before.NetProfit);
    }
}
