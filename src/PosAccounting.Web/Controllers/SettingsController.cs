using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Common;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.SettingsManage)]
public class SettingsController : Controller
{
    private readonly AppDbContext _db;
    private readonly DbInitializer _init;

    public SettingsController(AppDbContext db, DbInitializer init)
    {
        _db = db;
        _init = init;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var s = await _db.BusinessSettings.FirstAsync();
        return View(new SettingsViewModel
        {
            BusinessName = s.BusinessName,
            Address = s.Address,
            Phone = s.Phone,
            Email = s.Email,
            TaxNumber = s.TaxNumber,
            CurrencyCode = s.CurrencyCode,
            CurrencySymbol = s.CurrencySymbol,
            DefaultTaxRate = s.DefaultTaxRate,
            PricesIncludeTax = s.PricesIncludeTax,
            ReceiptHeader = s.ReceiptHeader,
            ReceiptFooter = s.ReceiptFooter,
            RequireJournalApproval = s.RequireJournalApproval,
            AllowNegativeStock = s.AllowNegativeStock,
            FiscalYearStartMonth = s.FiscalYearStartMonth
        });
    }

    [HttpPost]
    public async Task<IActionResult> Index(SettingsViewModel m)
    {
        var s = await _db.BusinessSettings.FirstAsync();
        if (m.FiscalYearStartMonth != s.FiscalYearStartMonth && await _db.FiscalYears.AnyAsync())
            ModelState.AddModelError(nameof(m.FiscalYearStartMonth), "The fiscal year start cannot change once fiscal years exist.");
        if (!ModelState.IsValid) return View(m);

        s.BusinessName = m.BusinessName; s.Address = m.Address; s.Phone = m.Phone; s.Email = m.Email; s.TaxNumber = m.TaxNumber;
        s.CurrencyCode = m.CurrencyCode.ToUpperInvariant(); s.CurrencySymbol = m.CurrencySymbol; s.DefaultTaxRate = m.DefaultTaxRate;
        s.PricesIncludeTax = m.PricesIncludeTax; s.ReceiptHeader = m.ReceiptHeader; s.ReceiptFooter = m.ReceiptFooter;
        s.RequireJournalApproval = m.RequireJournalApproval; s.AllowNegativeStock = m.AllowNegativeStock;
        s.FiscalYearStartMonth = m.FiscalYearStartMonth;
        s.UpdatedAt = DateTime.UtcNow; s.UpdatedBy = User.Identity?.Name;
        await _db.SaveChangesAsync();
        TempData["Success"] = "Settings were saved.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> FiscalYears()
        => View(await _db.FiscalYears.Include(f => f.Periods).OrderByDescending(f => f.StartDate).ToListAsync());

    [HttpPost]
    public async Task<IActionResult> OpenNextFiscalYear()
    {
        var last = await _db.FiscalYears.OrderByDescending(f => f.EndDate).FirstOrDefaultAsync();
        var date = last is null ? DateOnly.FromDateTime(DateTime.Today) : last.EndDate.AddDays(1);
        await _init.SeedFiscalYearAsync(date);
        TempData["Success"] = "The next fiscal year was opened.";
        return RedirectToAction(nameof(FiscalYears));
    }

    [HttpPost]
    public async Task<IActionResult> TogglePeriod(int id)
    {
        var p = await _db.AccountingPeriods.Include(x => x.FiscalYear).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new BusinessRuleException("Period not found.");
        if (p.FiscalYear!.IsClosed) throw new BusinessRuleException("The fiscal year is closed, so its periods cannot be reopened.");
        p.IsClosed = !p.IsClosed;
        await _db.SaveChangesAsync();
        TempData["Success"] = $"{p.Name} is now {(p.IsClosed ? "closed" : "open")}.";
        return RedirectToAction(nameof(FiscalYears));
    }

    /// <summary>Posts the year-end closing entry (profit to Retained Earnings) and locks every period of the year.</summary>
    [HttpPost]
    public async Task<IActionResult> CloseFiscalYear(int id, [FromServices] PosAccounting.Application.Accounting.IFinancialStatementService statements)
    {
        var entryId = await statements.CloseFiscalYearAsync(id);
        TempData["Success"] = entryId > 0
            ? "The fiscal year is closed. Its profit was moved to Retained Earnings by the closing entry, and all its periods are locked."
            : "The fiscal year is closed. There was no profit or loss to move, and all its periods are locked.";
        return RedirectToAction(nameof(FiscalYears));
    }
}
