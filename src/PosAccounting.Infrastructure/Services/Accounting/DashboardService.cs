using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Dashboard;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

/// <summary>
/// Every dashboard figure is read from SQL Server. Balances come from posted journal lines,
/// never from stored totals.
/// </summary>
public class DashboardService : IDashboardService
{
    private readonly AppDbContext _db;
    public DashboardService(AppDbContext db) => _db = db;

    private IQueryable<Domain.Entities.JournalEntryLine> PostedLines(DateOnly from, DateOnly to)
        => _db.JournalEntryLines.Where(l =>
            (l.JournalEntry!.Status == JournalStatus.Posted || l.JournalEntry.Status == JournalStatus.Reversed)
            && l.JournalEntry.EntryDate >= from && l.JournalEntry.EntryDate <= to);

    public async Task<DashboardStats> GetStatsAsync(DateOnly asOf, CancellationToken ct = default)
    {
        var monthStart = new DateOnly(asOf.Year, asOf.Month, 1);
        var dayStart = asOf.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);
        var monthStartDt = monthStart.ToDateTime(TimeOnly.MinValue);

        var activeSales = _db.Sales.Where(s => s.Status != SaleStatus.Void);
        var todays = await activeSales.Where(s => s.SaleDate >= dayStart && s.SaleDate < dayEnd).SumAsync(s => (decimal?)s.GrandTotal, ct) ?? 0;
        var monthly = await activeSales.Where(s => s.SaleDate >= monthStartDt && s.SaleDate < dayEnd).SumAsync(s => (decimal?)s.GrandTotal, ct) ?? 0;
        var purchases = await _db.Purchases
            .Where(p => p.Status != PurchaseStatus.Cancelled && p.Status != PurchaseStatus.Draft
                        && p.OrderDate >= monthStart && p.OrderDate <= asOf)
            .SumAsync(p => (decimal?)p.GrandTotal, ct) ?? 0;

        // Month-to-date profit and loss figures by account sub-type.
        var pl = await PostedLines(monthStart, asOf)
            .GroupBy(l => new { l.Account!.Type, l.Account.SubType })
            .Select(g => new { g.Key.Type, g.Key.SubType, Dr = g.Sum(x => x.Debit), Cr = g.Sum(x => x.Credit) })
            .ToListAsync(ct);
        decimal CreditBal(Func<AccountSubType, bool> f, AccountType t) => pl.Where(x => x.Type == t && f(x.SubType)).Sum(x => x.Cr - x.Dr);
        decimal DebitBal(Func<AccountSubType, bool> f) => pl.Where(x => x.Type == AccountType.Expense && f(x.SubType)).Sum(x => x.Dr - x.Cr);

        var netSales = CreditBal(s => s is AccountSubType.OperatingRevenue or AccountSubType.ContraRevenue, AccountType.Revenue);
        var totalRevenue = CreditBal(_ => true, AccountType.Revenue);
        var cogs = DebitBal(s => s == AccountSubType.CostOfSales);
        var expenses = DebitBal(s => s != AccountSubType.CostOfSales);

        // Balances at the as-of date, from the beginning of time.
        var balances = await PostedLines(DateOnly.MinValue, asOf)
            .Where(l => l.Account!.IsCashOrBank || l.Account.SystemKey == SystemAccounts.AccountsReceivable
                        || l.Account.SystemKey == SystemAccounts.AccountsPayable)
            .GroupBy(l => new { l.Account!.SystemKey, l.Account.IsCashOrBank })
            .Select(g => new { g.Key.SystemKey, g.Key.IsCashOrBank, Net = g.Sum(x => x.Debit - x.Credit) })
            .ToListAsync(ct);

        var cash = balances.Where(b => b.SystemKey == SystemAccounts.Cash).Sum(b => b.Net);
        var bank = balances.Where(b => b.IsCashOrBank && b.SystemKey != SystemAccounts.Cash).Sum(b => b.Net);
        var ar = balances.Where(b => b.SystemKey == SystemAccounts.AccountsReceivable).Sum(b => b.Net);
        var ap = -balances.Where(b => b.SystemKey == SystemAccounts.AccountsPayable).Sum(b => b.Net);

        var inventory = await _db.Inventory.SumAsync(i => (decimal?)(i.Quantity * i.Product!.AverageCost), ct) ?? 0;

        return new DashboardStats(todays, monthly, purchases, totalRevenue, expenses + cogs,
            netSales - cogs, totalRevenue - cogs - expenses, cash, bank, ar, ap,
            Math.Round(inventory, 2), monthStart, asOf);
    }

    public async Task<IReadOnlyList<RecentJournal>> GetRecentJournalsAsync(int count, CancellationToken ct = default)
        => (await _db.JournalEntries
                .Where(j => j.Status == JournalStatus.Posted || j.Status == JournalStatus.Reversed)
                .OrderByDescending(j => j.PostedAt).ThenByDescending(j => j.Id)
                .Take(count)
                .Select(j => new { j.Id, j.EntryNumber, j.EntryDate, j.Description, j.SourceType, Amount = j.Lines.Sum(l => l.Debit) })
                .ToListAsync(ct))
            .Select(j => new RecentJournal(j.Id, j.EntryNumber, j.EntryDate, j.Description, j.SourceType.ToString(), j.Amount))
            .ToList();

    public async Task<IReadOnlyList<LowStockItem>> GetLowStockAsync(int count, CancellationToken ct = default)
        => await _db.Products
            .Where(p => p.Status == ProductStatus.Active)
            .Select(p => new { p.Id, p.Name, p.Sku, Qty = p.Stock.Sum(s => (decimal?)s.Quantity) ?? 0, p.MinimumStockLevel })
            .Where(p => p.Qty <= p.MinimumStockLevel)
            .OrderBy(p => p.Qty - p.MinimumStockLevel)
            .Take(count)
            .Select(p => new LowStockItem(p.Id, p.Name, p.Sku, p.Qty, p.MinimumStockLevel))
            .ToListAsync(ct);
}
