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

    public async Task<DashboardCharts> GetChartsAsync(DateOnly asOf, CancellationToken ct = default)
    {
        var firstMonth = new DateOnly(asOf.Year, asOf.Month, 1).AddMonths(-11);
        var startDt = firstMonth.ToDateTime(TimeOnly.MinValue);
        var endDt = asOf.AddDays(1).ToDateTime(TimeOnly.MinValue);

        var sales = await _db.Sales.AsNoTracking().Where(s => s.Status != SaleStatus.Void && s.SaleDate >= startDt && s.SaleDate < endDt)
            .GroupBy(s => new { s.SaleDate.Year, s.SaleDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Net = g.Sum(s => s.GrandTotal - s.TaxAmount) }).ToListAsync(ct);
        var purchases = await _db.Purchases.AsNoTracking()
            .Where(p => p.Status != PurchaseStatus.Cancelled && p.Status != PurchaseStatus.Draft && p.OrderDate >= firstMonth && p.OrderDate <= asOf)
            .GroupBy(p => new { p.OrderDate.Year, p.OrderDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Total = g.Sum(p => p.GrandTotal - p.TaxAmount) }).ToListAsync(ct);
        // Profit per month = revenue minus expenses from posted journal lines (closing entries excluded).
        var profit = await PostedLines(firstMonth, asOf)
            .Where(l => (l.Account!.Type == AccountType.Revenue || l.Account.Type == AccountType.Expense) && l.JournalEntry!.SourceType != JournalSourceType.YearEndClosing)
            .GroupBy(l => new { l.JournalEntry!.EntryDate.Year, l.JournalEntry.EntryDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Profit = g.Sum(l => l.Credit - l.Debit) }).ToListAsync(ct);

        var months = Enumerable.Range(0, 12).Select(i => firstMonth.AddMonths(i)).Select(m => new MonthPoint(
            m.ToString("MMM yy"),
            sales.Where(x => x.Year == m.Year && x.Month == m.Month).Sum(x => x.Net),
            purchases.Where(x => x.Year == m.Year && x.Month == m.Month).Sum(x => x.Total),
            profit.Where(x => x.Year == m.Year && x.Month == m.Month).Sum(x => x.Profit))).ToList();

        var dayStart = asOf.AddDays(-29);
        var dayStartDt = dayStart.ToDateTime(TimeOnly.MinValue);
        var daily = await _db.Sales.AsNoTracking().Where(s => s.Status != SaleStatus.Void && s.SaleDate >= dayStartDt && s.SaleDate < endDt)
            .GroupBy(s => s.SaleDate.Date).Select(g => new { Day = g.Key, Net = g.Sum(s => s.GrandTotal - s.TaxAmount) }).ToListAsync(ct);
        var days = Enumerable.Range(0, 30).Select(i => dayStart.AddDays(i))
            .Select(d => new DayPoint(d, daily.Where(x => DateOnly.FromDateTime(x.Day) == d).Sum(x => x.Net))).ToList();

        var monthStartDt = new DateOnly(asOf.Year, asOf.Month, 1).ToDateTime(TimeOnly.MinValue);
        var items = _db.SaleItems.AsNoTracking().Where(i => i.Sale!.Status != SaleStatus.Void && i.Sale.SaleDate >= monthStartDt && i.Sale.SaleDate < endDt);
        var byCategory = await items.GroupBy(i => i.Product!.Category!.Name)
            .Select(g => new { g.Key, Amount = g.Sum(i => i.LineTotal - i.TaxAmount) }).OrderByDescending(x => x.Amount).Take(6)
            .Select(x => new NamedAmount(x.Key, x.Amount)).ToListAsync(ct);
        var top = await items.GroupBy(i => i.Product!.Name)
            .Select(g => new { g.Key, Amount = g.Sum(i => i.LineTotal - i.TaxAmount) }).OrderByDescending(x => x.Amount).Take(5)
            .Select(x => new NamedAmount(x.Key, x.Amount)).ToListAsync(ct);
        return new DashboardCharts(months, days, byCategory, top);
    }
}
