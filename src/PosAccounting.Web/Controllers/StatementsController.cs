using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Reports;
using PosAccounting.Application.Security;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;

namespace PosAccounting.Web.Controllers;

/// <summary>Trial Balance, Profit and Loss, Balance Sheet and Cash Flow, with comparison periods, drill-down and export.</summary>
[HasPermission(Permissions.FinancialStatementsView)]
public class StatementsController : Controller
{
    private readonly IFinancialStatementService _statements;
    private readonly ReportExporter _exporter;
    private readonly AppDbContext _db;

    public StatementsController(IFinancialStatementService statements, ReportExporter exporter, AppDbContext db)
    {
        _statements = statements;
        _exporter = exporter;
        _db = db;
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private async Task<DateOnly> FiscalYearStartAsync(DateOnly d)
        => await _db.FiscalYears.Where(f => f.StartDate <= d && f.EndDate >= d).Select(f => (DateOnly?)f.StartDate).FirstOrDefaultAsync()
           ?? new DateOnly(d.Year, 1, 1);

    private Func<int, string> LedgerLink(DateOnly from, DateOnly to)
        => id => Url.Action("Index", "Ledger", new { accountId = id, from = from.ToString("yyyy-MM-dd"), to = to.ToString("yyyy-MM-dd") })!;

    private async Task<IActionResult> Show(ReportTable table, string? format, string kind)
    {
        if (ReportExporter.IsExport(format)) return await _exporter.ExportAsync(table, format!);
        ViewBag.Kind = kind;
        return View("Show", table);
    }

    public IActionResult Index() => View();

    public async Task<IActionResult> TrialBalance(DateOnly? asOf, string? format)
    {
        var date = asOf ?? Today;
        ViewBag.AsOf = date;
        var tb = await _statements.TrialBalanceAsync(date);
        return await Show(StatementTables.TrialBalance(tb, LedgerLink(await FiscalYearStartAsync(date), date)), format, "tb");
    }

    /// <param name="compare">none, previous (the period of the same length just before) or lastyear (same dates a year earlier).</param>
    public async Task<IActionResult> ProfitLoss(DateOnly? from, DateOnly? to, string? compare, string? format)
    {
        var end = to ?? Today;
        var start = from ?? await FiscalYearStartAsync(end);
        DateOnly? cf = null, ct = null;
        if (compare == "previous")
        {
            var days = end.DayNumber - start.DayNumber;
            ct = start.AddDays(-1);
            cf = ct.Value.AddDays(-days);
        }
        else if (compare == "lastyear")
        {
            cf = start.AddYears(-1);
            ct = end.AddYears(-1);
        }
        ViewBag.From = start; ViewBag.To = end; ViewBag.Compare = compare ?? "none";
        var pl = await _statements.ProfitAndLossAsync(start, end, cf, ct);
        return await Show(StatementTables.ProfitAndLoss(pl, LedgerLink(start, end)), format, "pl");
    }

    public async Task<IActionResult> BalanceSheet(DateOnly? asOf, DateOnly? compareAsOf, bool compare = false, string? format = null)
    {
        var date = asOf ?? Today;
        DateOnly? cmp = compare ? compareAsOf ?? date.AddYears(-1) : null;
        ViewBag.AsOf = date; ViewBag.CompareAsOf = cmp; ViewBag.CompareOn = compare;
        var bs = await _statements.BalanceSheetAsync(date, cmp);
        return await Show(StatementTables.BalanceSheet(bs, LedgerLink(await FiscalYearStartAsync(date), date)), format, "bs");
    }

    public async Task<IActionResult> CashFlow(DateOnly? from, DateOnly? to, string? format)
    {
        var end = to ?? Today;
        var start = from ?? await FiscalYearStartAsync(end);
        ViewBag.From = start; ViewBag.To = end;
        var cf = await _statements.CashFlowAsync(start, end);
        return await Show(StatementTables.CashFlow(cf, LedgerLink(start, end)), format, "cf");
    }
}
