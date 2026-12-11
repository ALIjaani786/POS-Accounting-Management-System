using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

/// <summary>
/// Calculates the ledger and the four financial statements from posted journal lines.
/// Sign convention inside this class: "net" is always debit minus credit. Assets and expenses
/// are reported as net; liabilities, equity and revenue as minus net (credit balances shown positive).
/// </summary>
public class FinancialStatementService : IFinancialStatementService
{
    private static readonly JournalStatus[] Booked = { JournalStatus.Posted, JournalStatus.Reversed };

    private readonly AppDbContext _db;
    private readonly IJournalPostingService _journals;

    public FinancialStatementService(AppDbContext db, IJournalPostingService journals)
    {
        _db = db;
        _journals = journals;
    }

    private sealed record AccountInfo(int Id, string Code, string Name, AccountType Type, AccountSubType SubType,
        CashFlowCategory Flow, bool IsCashOrBank, string? SystemKey);

    private async Task<List<AccountInfo>> AccountsAsync(CancellationToken ct) =>
        await _db.Accounts.AsNoTracking().Where(a => !a.IsGroup)
            .OrderBy(a => a.Code)
            .Select(a => new AccountInfo(a.Id, a.Code, a.Name, a.Type, a.SubType, a.CashFlowCategory, a.IsCashOrBank, a.SystemKey))
            .ToListAsync(ct);

    private IQueryable<JournalEntryLine> BookedLines() =>
        _db.JournalEntryLines.AsNoTracking().Where(l => Booked.Contains(l.JournalEntry!.Status));

    /// <summary>Debit and credit totals per account for entries dated in [from, to]. A null from means "since the beginning".</summary>
    private async Task<Dictionary<int, (decimal Debit, decimal Credit)>> TotalsAsync(DateOnly? from, DateOnly to,
        bool excludeClosing = false, CancellationToken ct = default)
    {
        var q = BookedLines().Where(l => l.JournalEntry!.EntryDate <= to);
        if (from is DateOnly f) q = q.Where(l => l.JournalEntry!.EntryDate >= f);
        if (excludeClosing) q = q.Where(l => l.JournalEntry!.SourceType != JournalSourceType.YearEndClosing);
        var rows = await q.GroupBy(l => l.AccountId)
            .Select(g => new { g.Key, Debit = g.Sum(x => x.Debit), Credit = g.Sum(x => x.Credit) })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Key, r => (r.Debit, r.Credit));
    }

    private static decimal Net(Dictionary<int, (decimal Debit, decimal Credit)> t, int id)
        => t.TryGetValue(id, out var v) ? v.Debit - v.Credit : 0m;

    // ------------------------------------------------------------------ Trial balance

    public async Task<TrialBalance> TrialBalanceAsync(DateOnly asOf, CancellationToken ct = default)
    {
        var accounts = await AccountsAsync(ct);
        var totals = await TotalsAsync(null, asOf, ct: ct);
        var rows = new List<TrialBalanceRow>();
        foreach (var a in accounts)
        {
            var net = Net(totals, a.Id);
            if (net == 0) continue;
            rows.Add(new TrialBalanceRow(a.Id, a.Code, a.Name, a.Type, net > 0 ? net : 0, net < 0 ? -net : 0));
        }
        return new TrialBalance(asOf, rows, rows.Sum(r => r.Debit), rows.Sum(r => r.Credit));
    }

    // ------------------------------------------------------------------ Profit and loss

    public async Task<ProfitAndLoss> ProfitAndLossAsync(DateOnly from, DateOnly to, DateOnly? compareFrom = null,
        DateOnly? compareTo = null, CancellationToken ct = default)
    {
        if (to < from) throw new BusinessRuleException("The end date must be on or after the start date.");
        var hasCompare = compareFrom is not null && compareTo is not null;
        var accounts = (await AccountsAsync(ct)).Where(a => a.Type is AccountType.Revenue or AccountType.Expense).ToList();
        var cur = await TotalsAsync(from, to, excludeClosing: true, ct);
        var cmp = hasCompare ? await TotalsAsync(compareFrom, compareTo!.Value, excludeClosing: true, ct) : null;

        var lines = new List<StatementLine>();

        // Revenue figures are credit balances (minus net); expense figures are debit balances (net).
        decimal? C(Func<Dictionary<int, (decimal, decimal)>, decimal> f) => cmp is null ? null : f(cmp);

        decimal Section(string title, IEnumerable<AccountInfo> accs, bool credit, string totalLabel,
            out decimal? compareTotal, bool showHeader = true)
        {
            var list = accs.ToList();
            decimal Sum(Dictionary<int, (decimal Debit, decimal Credit)> t) => list.Sum(a => credit ? -Net(t, a.Id) : Net(t, a.Id));
            var total = Sum(cur);
            compareTotal = C(Sum);
            if (showHeader) lines.Add(new StatementLine(title, null, Kind: StatementLineKind.Header, Indent: 0));
            foreach (var a in list)
            {
                var v = credit ? -Net(cur, a.Id) : Net(cur, a.Id);
                decimal? cv = cmp is null ? null : credit ? -Net(cmp, a.Id) : Net(cmp, a.Id);
                if (v == 0 && (cv ?? 0) == 0) continue;
                lines.Add(new StatementLine(a.Name, v, cv, StatementLineKind.Account, a.Id, a.Code));
            }
            lines.Add(new StatementLine(totalLabel, total, compareTotal, StatementLineKind.Subtotal, Indent: 0));
            return total;
        }

        var netSales = Section("Revenue", accounts.Where(a => a.Type == AccountType.Revenue && a.SubType != AccountSubType.OtherIncome),
            true, "Net sales", out var cNetSales);
        var cos = Section("Cost of sales", accounts.Where(a => a.Type == AccountType.Expense && a.SubType == AccountSubType.CostOfSales),
            false, "Total cost of sales", out var cCos);
        var gross = netSales - cos;
        decimal? cGross = hasCompare ? cNetSales - cCos : null;
        lines.Add(new StatementLine("Gross profit", gross, cGross, StatementLineKind.Total, Indent: 0));

        var opex = Section("Operating expenses", accounts.Where(a => a.Type == AccountType.Expense && a.SubType is not (AccountSubType.CostOfSales or AccountSubType.OtherExpense or AccountSubType.TaxExpense)),
            false, "Total operating expenses", out var cOpex);
        var operating = gross - opex;
        decimal? cOperating = hasCompare ? cGross - cOpex : null;
        lines.Add(new StatementLine("Operating profit", operating, cOperating, StatementLineKind.Total, Indent: 0));

        var other = Section("Other income", accounts.Where(a => a.Type == AccountType.Revenue && a.SubType == AccountSubType.OtherIncome), true, "Total other income", out var cOther);
        var otherExp = Section("Other expenses", accounts.Where(a => a.Type == AccountType.Expense && a.SubType == AccountSubType.OtherExpense), false, "Total other expenses", out var cOtherExp);
        var beforeTax = operating + other - otherExp;
        decimal? cBeforeTax = hasCompare ? cOperating + cOther - cOtherExp : null;
        lines.Add(new StatementLine("Profit before tax", beforeTax, cBeforeTax, StatementLineKind.Total, Indent: 0));

        var tax = Section("Taxation", accounts.Where(a => a.Type == AccountType.Expense && a.SubType == AccountSubType.TaxExpense), false, "Total tax", out var cTax);
        var net = beforeTax - tax;
        decimal? cNet = hasCompare ? cBeforeTax - cTax : null;
        lines.Add(new StatementLine(net >= 0 ? "Net profit" : "Net loss", net, cNet, StatementLineKind.Total, Indent: 0));

        return new ProfitAndLoss(from, to, compareFrom, compareTo, lines, netSales, gross, net, cNet);
    }

    // ------------------------------------------------------------------ Balance sheet

    private async Task<DateOnly> FiscalYearStartAsync(DateOnly date, CancellationToken ct)
    {
        var start = await _db.FiscalYears.AsNoTracking()
            .Where(f => f.StartDate <= date && f.EndDate >= date)
            .Select(f => (DateOnly?)f.StartDate).FirstOrDefaultAsync(ct);
        if (start is not null) return start.Value;
        var month = await _db.BusinessSettings.Select(s => s.FiscalYearStartMonth).FirstOrDefaultAsync(ct);
        if (month is < 1 or > 12) month = 7;
        var y = date.Month >= month ? date.Year : date.Year - 1;
        return new DateOnly(y, month, 1);
    }

    private sealed record BsFigures(Dictionary<int, decimal> Net, decimal CurrentYearProfit, decimal UnclosedPriorProfit);

    private async Task<BsFigures> BalanceFiguresAsync(List<AccountInfo> accounts, DateOnly asOf, CancellationToken ct)
    {
        var totals = await TotalsAsync(null, asOf, ct: ct);
        var net = accounts.ToDictionary(a => a.Id, a => Net(totals, a.Id));
        var plIds = accounts.Where(a => a.Type is AccountType.Revenue or AccountType.Expense).Select(a => a.Id).ToHashSet();
        // Profit not yet closed to Retained Earnings = credit balance left on revenue and expense accounts.
        var unclosed = -plIds.Sum(id => net[id]);
        var fyStart = await FiscalYearStartAsync(asOf, ct);
        var year = await TotalsAsync(fyStart, asOf, excludeClosing: true, ct);
        var cyp = -plIds.Sum(id => Net(year, id));
        return new BsFigures(net, cyp, unclosed - cyp);
    }

    public async Task<BalanceSheet> BalanceSheetAsync(DateOnly asOf, DateOnly? compareAsOf = null, CancellationToken ct = default)
    {
        var accounts = await AccountsAsync(ct);
        var cur = await BalanceFiguresAsync(accounts, asOf, ct);
        var cmp = compareAsOf is DateOnly c ? await BalanceFiguresAsync(accounts, c, ct) : null;
        var lines = new List<StatementLine>();
        var diagnostics = new List<string>();

        decimal AddGroup(string title, IEnumerable<(string Label, int? Id, string? Code, decimal Cur, decimal? Cmp)> items, out decimal? cmpTotal)
        {
            var list = items.Where(i => i.Cur != 0 || (i.Cmp ?? 0) != 0).ToList();
            var total = list.Sum(i => i.Cur);
            cmpTotal = cmp is null ? null : list.Sum(i => i.Cmp ?? 0);
            if (list.Count == 0) return 0;
            lines.Add(new StatementLine(title, null, Kind: StatementLineKind.Header, Indent: 0));
            foreach (var i in list) lines.Add(new StatementLine(i.Label, i.Cur, i.Cmp, StatementLineKind.Account, i.Id, i.Code));
            lines.Add(new StatementLine("Total " + title.ToLowerInvariant(), total, cmpTotal, StatementLineKind.Subtotal, Indent: 0));
            return total;
        }

        decimal V(BsFigures f, int id) => f.Net[id];
        decimal? CV(int id) => cmp is null ? null : cmp.Net[id];
        bool IsOverdraft(AccountInfo a, BsFigures f) => a.IsCashOrBank && V(f, a.Id) < 0;
        // Cash in hand cannot really go below zero, so it gets its own label and a warning below.
        static bool IsPhysicalCash(AccountInfo a) => a.SystemKey == SystemAccounts.Cash;

        // Assets. Cash and bank accounts with a credit balance move to liabilities as an overdraft.
        var assets = accounts.Where(a => a.Type == AccountType.Asset).ToList();
        var currentAssets = AddGroup("Current assets", assets.Where(a => a.SubType is not (AccountSubType.NonCurrentAsset or AccountSubType.ContraAsset))
            .Select(a => (a.Name, (int?)a.Id, (string?)a.Code,
                IsOverdraft(a, cur) ? 0m : V(cur, a.Id),
                cmp is null ? (decimal?)null : IsOverdraft(a, cmp) ? 0m : CV(a.Id))), out var cCurrentAssets);
        var nonCurrent = AddGroup("Non-current assets", assets.Where(a => a.SubType is AccountSubType.NonCurrentAsset or AccountSubType.ContraAsset)
            .Select(a => (a.Name, (int?)a.Id, (string?)a.Code, V(cur, a.Id), CV(a.Id))), out var cNonCurrent);
        var totalAssets = currentAssets + nonCurrent;
        decimal? cTotalAssets = cmp is null ? null : cCurrentAssets + cNonCurrent;
        lines.Add(new StatementLine("Total assets", totalAssets, cTotalAssets, StatementLineKind.Total, Indent: 0));

        // Liabilities (credit balances shown positive).
        var liabilities = accounts.Where(a => a.Type == AccountType.Liability).ToList();
        var overdrafts = assets.Where(a => a.IsCashOrBank && (V(cur, a.Id) < 0 || (cmp is not null && CV(a.Id) < 0)))
            .Select(a => ((IsPhysicalCash(a) ? "Cash overdrawn: " : "Bank overdraft: ") + a.Name, (int?)a.Id, (string?)a.Code,
                V(cur, a.Id) < 0 ? -V(cur, a.Id) : 0m,
                cmp is null ? (decimal?)null : CV(a.Id) < 0 ? -CV(a.Id) : 0m));
        var currentLiab = AddGroup("Current liabilities",
            liabilities.Where(a => a.SubType != AccountSubType.NonCurrentLiability)
                .Select(a => (a.Name, (int?)a.Id, (string?)a.Code, -V(cur, a.Id), -CV(a.Id)))
                .Concat(overdrafts), out var cCurrentLiab);
        var nonCurrentLiab = AddGroup("Non-current liabilities",
            liabilities.Where(a => a.SubType == AccountSubType.NonCurrentLiability)
                .Select(a => (a.Name, (int?)a.Id, (string?)a.Code, -V(cur, a.Id), -CV(a.Id))), out var cNonCurrentLiab);
        var totalLiab = currentLiab + nonCurrentLiab;
        decimal? cTotalLiab = cmp is null ? null : cCurrentLiab + cNonCurrentLiab;
        lines.Add(new StatementLine("Total liabilities", totalLiab, cTotalLiab, StatementLineKind.Total, Indent: 0));

        // Equity: posted equity balances plus profit that has not been closed yet.
        var equityAccounts = accounts.Where(a => a.Type == AccountType.Equity && a.SubType != AccountSubType.CurrentYearProfit).ToList();
        var equityItems = equityAccounts.Select(a =>
        {
            var v = -V(cur, a.Id);
            var cv = -CV(a.Id);
            if (a.SubType == AccountSubType.RetainedEarnings)
            {
                v += cur.UnclosedPriorProfit;
                if (cmp is not null) cv += cmp.UnclosedPriorProfit;
            }
            return (a.Name, (int?)a.Id, (string?)a.Code, v, cv);
        }).ToList();
        var cyp = accounts.FirstOrDefault(a => a.SubType == AccountSubType.CurrentYearProfit);
        equityItems.Add((cur.CurrentYearProfit >= 0 ? "Current year profit" : "Current year loss", null, cyp?.Code,
            cur.CurrentYearProfit, cmp?.CurrentYearProfit));
        if (!equityAccounts.Any(a => a.SubType == AccountSubType.RetainedEarnings) && cur.UnclosedPriorProfit != 0)
            equityItems.Add(("Retained earnings (unclosed prior years)", null, null, cur.UnclosedPriorProfit, cmp?.UnclosedPriorProfit));
        var totalEquity = AddGroup("Equity", equityItems, out var cTotalEquity);
        lines.Add(new StatementLine("Total liabilities and equity", totalLiab + totalEquity,
            cmp is null ? null : cTotalLiab + cTotalEquity, StatementLineKind.Total, Indent: 0));

        // Diagnostics: balances on the "wrong" side usually mean a posting to the wrong account.
        foreach (var a in accounts)
        {
            var v = V(cur, a.Id);
            if (v == 0) continue;
            var wrongSide = a.Type switch
            {
                AccountType.Asset => a.SubType == AccountSubType.ContraAsset ? v > 0 : v < 0 && !a.IsCashOrBank,
                AccountType.Liability => v > 0,
                AccountType.Equity => a.SubType == AccountSubType.Drawings ? v < 0 : v > 0 && a.SubType != AccountSubType.RetainedEarnings,
                _ => false
            };
            if (a.IsCashOrBank && v < 0 && IsPhysicalCash(a))
                diagnostics.Add($"{a.Code} {a.Name} is {Math.Abs(v):N2} below zero. More cash has been paid out than was recorded as received: check for missing receipts, or payments that were really made from the bank.");
            if (wrongSide)
                diagnostics.Add($"{a.Code} {a.Name} has an unusual {(v > 0 ? "debit" : "credit")} balance of {Math.Abs(v):N2}. Check the postings to this account.");
        }
        var difference = totalAssets - (totalLiab + totalEquity);
        if (difference != 0)
        {
            var tb = await TrialBalanceAsync(asOf, ct);
            diagnostics.Insert(0, tb.IsBalanced
                ? $"Assets and liabilities plus equity differ by {difference:N2}, although the trial balance balances. An account may have an unexpected type; check the chart of accounts."
                : $"The trial balance does not balance (debits {tb.TotalDebit:N2}, credits {tb.TotalCredit:N2}). Look for entries posted outside the application.");
        }

        return new BalanceSheet(asOf, compareAsOf, lines, totalAssets, totalLiab, totalEquity,
            cTotalAssets, cmp is null ? null : cTotalLiab + cTotalEquity, diagnostics);
    }

    // ------------------------------------------------------------------ Cash flow (direct method)

    public async Task<CashFlowStatement> CashFlowAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (to < from) throw new BusinessRuleException("The end date must be on or after the start date.");
        var accounts = (await AccountsAsync(ct)).ToDictionary(a => a.Id);
        var cashIds = accounts.Values.Where(a => a.IsCashOrBank).Select(a => a.Id).ToHashSet();

        var opening = await BookedLines().Where(l => cashIds.Contains(l.AccountId) && l.JournalEntry!.EntryDate < from)
            .SumAsync(l => (decimal?)(l.Debit - l.Credit), ct) ?? 0m;
        var closing = await BookedLines().Where(l => cashIds.Contains(l.AccountId) && l.JournalEntry!.EntryDate <= to)
            .SumAsync(l => (decimal?)(l.Debit - l.Credit), ct) ?? 0m;

        // Every entry in the period that touches cash: the cash moved is explained by its other lines.
        var lines = await BookedLines()
            .Where(l => l.JournalEntry!.EntryDate >= from && l.JournalEntry!.EntryDate <= to
                        && l.JournalEntry!.Lines.Any(x => cashIds.Contains(x.AccountId)))
            .Select(l => new { l.JournalEntryId, l.AccountId, l.Debit, l.Credit })
            .ToListAsync(ct);

        // Inflow from a non-cash line = its credit minus its debit (e.g. a credit to Sales is cash received).
        var byAccount = lines.Where(l => !cashIds.Contains(l.AccountId))
            .GroupBy(l => l.AccountId)
            .Select(g => new { Account = accounts[g.Key], Amount = g.Sum(x => x.Credit - x.Debit) })
            .Where(x => x.Amount != 0)
            .ToList();

        CashFlowCategory Cat(AccountInfo a) => a.Flow == CashFlowCategory.None ? CashFlowCategory.Operating : a.Flow;
        var result = new List<StatementLine>();
        decimal Section(CashFlowCategory cat, string title)
        {
            var items = byAccount.Where(x => Cat(x.Account) == cat).OrderByDescending(x => x.Amount).ToList();
            result.Add(new StatementLine(title, null, Kind: StatementLineKind.Header, Indent: 0));
            foreach (var x in items)
            {
                var label = (x.Amount >= 0 ? "Received: " : "Paid: ") + x.Account.Name;
                result.Add(new StatementLine(label, x.Amount, null, StatementLineKind.Account, x.Account.Id, x.Account.Code));
            }
            var total = items.Sum(x => x.Amount);
            result.Add(new StatementLine("Net cash from " + title.ToLowerInvariant().Replace("cash flows from ", ""), total, Kind: StatementLineKind.Subtotal, Indent: 0));
            return total;
        }

        var op = Section(CashFlowCategory.Operating, "Cash flows from operating activities");
        var inv = Section(CashFlowCategory.Investing, "Cash flows from investing activities");
        var fin = Section(CashFlowCategory.Financing, "Cash flows from financing activities");
        result.Add(new StatementLine("Net increase (decrease) in cash", op + inv + fin, Kind: StatementLineKind.Total, Indent: 0));
        result.Add(new StatementLine("Cash and bank at start of period", opening, Kind: StatementLineKind.Subtotal, Indent: 0));
        result.Add(new StatementLine("Cash and bank at end of period", closing, Kind: StatementLineKind.Total, Indent: 0));
        return new CashFlowStatement(from, to, result, opening, op, inv, fin, closing);
    }

    // ------------------------------------------------------------------ Ledger

    public async Task<AccountLedger> LedgerAsync(int accountId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var a = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == accountId, ct)
                ?? throw new BusinessRuleException("Account not found.");
        // A group account shows the combined ledger of all accounts under it.
        var ids = new List<int> { a.Id };
        if (a.IsGroup)
        {
            var all = await _db.Accounts.AsNoTracking().Select(x => new { x.Id, x.ParentId }).ToListAsync(ct);
            var frontier = new Queue<int>(new[] { a.Id });
            while (frontier.Count > 0)
            {
                var p = frontier.Dequeue();
                foreach (var child in all.Where(x => x.ParentId == p)) { ids.Add(child.Id); frontier.Enqueue(child.Id); }
            }
        }

        var opening = await BookedLines().Where(l => ids.Contains(l.AccountId) && l.JournalEntry!.EntryDate < from)
            .SumAsync(l => (decimal?)(l.Debit - l.Credit), ct) ?? 0m;
        var rows = await BookedLines()
            .Where(l => ids.Contains(l.AccountId) && l.JournalEntry!.EntryDate >= from && l.JournalEntry!.EntryDate <= to)
            .OrderBy(l => l.JournalEntry!.EntryDate).ThenBy(l => l.JournalEntryId).ThenBy(l => l.LineOrder)
            .Select(l => new
            {
                l.JournalEntry!.EntryDate,
                l.JournalEntryId,
                l.JournalEntry.EntryNumber,
                l.JournalEntry.SourceType,
                Description = l.Description ?? l.JournalEntry.Description,
                l.JournalEntry.Reference,
                Party = l.Customer != null ? l.Customer.Name : l.Supplier != null ? l.Supplier.Name : l.Employee != null ? l.Employee.FullName : null,
                l.Debit,
                l.Credit
            }).ToListAsync(ct);

        var running = opening;
        var lines = rows.Select(r =>
        {
            running += r.Debit - r.Credit;
            return new LedgerLine(r.EntryDate, r.JournalEntryId, r.EntryNumber, r.SourceType, r.Description, r.Reference, r.Party, r.Debit, r.Credit, running);
        }).ToList();
        return new AccountLedger(a.Id, a.Code, a.Name, a.Type, from, to, opening, lines,
            lines.Sum(l => l.Debit), lines.Sum(l => l.Credit), running);
    }

    // ------------------------------------------------------------------ Year-end closing

    public async Task<int> CloseFiscalYearAsync(int fiscalYearId, CancellationToken ct = default)
    {
        var year = await _db.FiscalYears.Include(f => f.Periods).FirstOrDefaultAsync(f => f.Id == fiscalYearId, ct)
                   ?? throw new BusinessRuleException("Fiscal year not found.");
        if (year.IsClosed) throw new BusinessRuleException($"{year.Name} is already closed.");
        if (await _db.FiscalYears.AnyAsync(f => f.EndDate < year.StartDate && !f.IsClosed, ct))
            throw new BusinessRuleException("Close the earlier fiscal years first.");
        var pending = await _db.JournalEntries.CountAsync(j => j.EntryDate >= year.StartDate && j.EntryDate <= year.EndDate
            && (j.Status == JournalStatus.Draft || j.Status == JournalStatus.PendingApproval), ct);
        if (pending > 0)
            throw new BusinessRuleException($"{pending} journal entr{(pending == 1 ? "y is" : "ies are")} still in draft or waiting for approval in {year.Name}. Post or delete them first.");
        if (year.Periods.Any(p => p.IsClosed))
        {
            // The closing entry is dated on the last day; that period must be open to receive it.
            var last = year.Periods.OrderBy(p => p.EndDate).Last();
            if (last.IsClosed) throw new BusinessRuleException($"Reopen {last.Name} so the closing entry can be posted, then close the year.");
        }

        var accounts = (await AccountsAsync(ct)).Where(a => a.Type is AccountType.Revenue or AccountType.Expense).ToList();
        var totals = await TotalsAsync(year.StartDate, year.EndDate, excludeClosing: true, ct);
        var lines = new List<JournalLineRequest>();
        foreach (var a in accounts)
        {
            var net = Net(totals, a.Id);
            if (net == 0) continue;
            lines.Add(net > 0
                ? new JournalLineRequest(a.Id, 0, net, "Close to retained earnings")
                : new JournalLineRequest(a.Id, -net, 0, "Close to retained earnings"));
        }
        int? entryId = null;
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        if (lines.Count > 0)
        {
            var profit = lines.Sum(l => l.Debit - l.Credit); // debits to revenue minus credits to expenses = profit
            var re = await _journals.GetSystemAccountIdAsync(SystemAccounts.RetainedEarnings, ct);
            if (profit != 0)
                lines.Add(profit > 0 ? new JournalLineRequest(re, 0, profit, "Profit for the year") : new JournalLineRequest(re, -profit, 0, "Loss for the year"));
            var entry = await _journals.PostAsync(new JournalEntryRequest(year.EndDate, $"Year-end closing {year.Name}", lines,
                JournalSourceType.YearEndClosing, year.Id, year.Name), ct);
            entryId = entry.Id;
        }
        foreach (var p in year.Periods) p.IsClosed = true;
        year.IsClosed = true;
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return entryId ?? 0;
    }
}
