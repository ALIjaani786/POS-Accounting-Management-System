using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Reports;
using PosAccounting.Application.Security;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

/// <summary>General ledger: every posted line of one account (or a group of accounts) with a running balance.</summary>
[HasPermission(Permissions.AccountsView)]
public class LedgerController : Controller
{
    private readonly IFinancialStatementService _statements;
    private readonly ReportExporter _exporter;
    private readonly AppDbContext _db;

    public LedgerController(IFinancialStatementService statements, ReportExporter exporter, AppDbContext db)
    {
        _statements = statements;
        _exporter = exporter;
        _db = db;
    }

    public async Task<IActionResult> Index(int? accountId, DateOnly? from, DateOnly? to, string? format)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.Today);
        var start = from ?? await _db.FiscalYears.Where(f => f.StartDate <= end && f.EndDate >= end).Select(f => (DateOnly?)f.StartDate).FirstOrDefaultAsync() ?? end.AddMonths(-1);
        ViewBag.Accounts = await _db.Accounts.AsNoTracking().OrderBy(a => a.Code)
            .Select(a => new AccountOption(a.Id, a.Code, a.Name, a.IsGroup)).ToListAsync();
        ViewBag.AccountId = accountId; ViewBag.From = start; ViewBag.To = end;
        if (accountId is null) return View(null);

        var ledger = await _statements.LedgerAsync(accountId.Value, start, end);
        if (ReportExporter.IsExport(format)) return await _exporter.ExportAsync(ToTable(ledger), format!);
        return View(ledger);
    }

    private static string Side(decimal v) => v == 0 ? "0.00" : $"{Math.Abs(v):N2} {(v > 0 ? "Dr" : "Cr")}";

    private static ReportTable ToTable(AccountLedger l)
    {
        var t = new ReportTable
        {
            Title = $"Ledger {l.Code} {l.Name}",
            Subtitle = $"{l.From:dd MMM yyyy} to {l.To:dd MMM yyyy}",
            Columns = new[]
            {
                new ReportColumn("Date", ColumnFormat.Date), new ReportColumn("Entry"), new ReportColumn("Description"), new ReportColumn("Party"),
                new ReportColumn("Debit", ColumnFormat.Money), new ReportColumn("Credit", ColumnFormat.Money), new ReportColumn("Balance")
            }
        };
        t.Rows.Add(new ReportRow(new object?[] { l.From, null, "Opening balance", null, null, null, Side(l.OpeningBalance) }, RowStyle.Subtotal));
        foreach (var x in l.Lines)
            t.Add(x.Date, x.EntryNumber, x.Description, x.Party, x.Debit == 0 ? null : x.Debit, x.Credit == 0 ? null : x.Credit, Side(x.Balance));
        t.Rows.Add(new ReportRow(new object?[] { l.To, null, "Closing balance", null, l.TotalDebit, l.TotalCredit, Side(l.ClosingBalance) }, RowStyle.Total));
        return t;
    }
}
