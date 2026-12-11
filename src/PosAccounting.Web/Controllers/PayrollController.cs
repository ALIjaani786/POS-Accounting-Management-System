using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.HR;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Entities;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.PayrollManage)]
public class PayrollController : Controller
{
    private readonly AppDbContext _db;
    private readonly IPayrollService _payroll;
    private readonly LookupService _lookups;

    public PayrollController(AppDbContext db, IPayrollService payroll, LookupService lookups)
    {
        _db = db;
        _payroll = payroll;
        _lookups = lookups;
    }

    public async Task<IActionResult> Index()
        => View(await _db.PayrollRuns.AsNoTracking().Include(p => p.Details).OrderByDescending(p => p.Year).ThenByDescending(p => p.Month).ToListAsync());

    [HttpPost]
    public async Task<IActionResult> Generate(int year, int month)
    {
        var id = await _payroll.GenerateAsync(year, month);
        TempData["Success"] = "Draft payroll created from salaries and attendance. Check it, then process it.";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var run = await _db.PayrollRuns.AsNoTracking().Include(p => p.Details).ThenInclude(d => d.Employee)
            .Include(p => p.PaymentAccount).FirstOrDefaultAsync(p => p.Id == id);
        if (run is null) return NotFound();
        ViewBag.PayFrom = await _lookups.CashAndBankAccountsAsync();
        return View(run);
    }

    [HttpPost]
    public async Task<IActionResult> SaveLines(int id, List<PayrollLineUpdate> lines)
    {
        await _payroll.UpdateLinesAsync(id, lines);
        TempData["Success"] = "Payroll recalculated.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Process(int id)
    {
        await _payroll.ProcessAsync(id);
        TempData["Success"] = "Payroll processed: salary expense and amounts owed to staff are posted.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Pay(int id, int paymentAccountId, DateOnly paidDate)
    {
        await _payroll.PayAsync(id, paymentAccountId, paidDate);
        TempData["Success"] = "Salaries paid and posted.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        await _payroll.DeleteDraftAsync(id);
        TempData["Success"] = "Draft payroll deleted.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Payslip(int id)
    {
        var d = await _db.Set<PayrollDetail>().AsNoTracking().Include(x => x.Employee).Include(x => x.PayrollRun)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFound();
        ViewBag.Business = await _db.BusinessSettings.AsNoTracking().FirstAsync();
        return View(d);
    }
}
