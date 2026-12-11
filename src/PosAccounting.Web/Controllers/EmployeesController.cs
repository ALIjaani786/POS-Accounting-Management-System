using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Common;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.EmployeesView)]
public class EmployeesController : Controller
{
    private readonly AppDbContext _db;
    private readonly IDocumentNumberService _numbers;

    public EmployeesController(AppDbContext db, IDocumentNumberService numbers)
    {
        _db = db;
        _numbers = numbers;
    }

    public async Task<IActionResult> Index(string? q, bool inactive = false)
    {
        var query = _db.Employees.AsNoTracking();
        if (!inactive) query = query.Where(e => e.IsActive);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(e => e.FullName.Contains(q) || e.Code.Contains(q) || e.Designation!.Contains(q) || e.Phone!.Contains(q));
        ViewBag.Q = q; ViewBag.Inactive = inactive;
        return View(await query.OrderBy(e => e.FullName).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var e = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        var monthStart = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
        ViewBag.Attendance = await _db.Attendance.AsNoTracking().Where(a => a.EmployeeId == id && a.Date >= monthStart)
            .GroupBy(a => a.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Status, x => x.Count);
        ViewBag.Payslips = await _db.Set<PayrollDetail>().AsNoTracking().Include(d => d.PayrollRun)
            .Where(d => d.EmployeeId == id).OrderByDescending(d => d.PayrollRun!.Year).ThenByDescending(d => d.PayrollRun!.Month).Take(24).ToListAsync();
        ViewBag.Owed = await _db.JournalEntryLines.Where(l => l.EmployeeId == id && l.Account!.SystemKey == PosAccounting.Application.Accounting.SystemAccounts.SalariesPayable
                && (l.JournalEntry!.Status == JournalStatus.Posted || l.JournalEntry.Status == JournalStatus.Reversed))
            .SumAsync(l => (decimal?)(l.Credit - l.Debit)) ?? 0m;
        return View(e);
    }

    [HasPermission(Permissions.EmployeesManage)]
    public IActionResult Create() => View("Edit", new EmployeeForm());

    [HasPermission(Permissions.EmployeesManage)]
    public async Task<IActionResult> Edit(int id)
    {
        var e = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        return View(new EmployeeForm
        {
            Id = e.Id,
            Code = e.Code,
            FullName = e.FullName,
            NationalId = e.NationalId,
            Designation = e.Designation,
            Department = e.Department,
            Phone = e.Phone,
            Email = e.Email,
            Address = e.Address,
            JoinDate = e.JoinDate,
            LeaveDate = e.LeaveDate,
            BasicSalary = e.BasicSalary,
            Allowances = e.Allowances,
            FixedDeductions = e.FixedDeductions,
            OvertimeRatePerHour = e.OvertimeRatePerHour,
            BankAccountNumber = e.BankAccountNumber,
            IsActive = e.IsActive
        });
    }

    [HasPermission(Permissions.EmployeesManage), HttpPost]
    public async Task<IActionResult> Save(EmployeeForm f)
    {
        if (f.LeaveDate is DateOnly l && l < f.JoinDate) ModelState.AddModelError(nameof(f.LeaveDate), "The leaving date cannot be before the joining date.");
        if (!string.IsNullOrWhiteSpace(f.NationalId) && await _db.Employees.AnyAsync(e => e.NationalId == f.NationalId && e.Id != f.Id))
            ModelState.AddModelError(nameof(f.NationalId), "Another employee already has this ID number.");
        if (!string.IsNullOrWhiteSpace(f.Code) && await _db.Employees.AnyAsync(e => e.Code == f.Code && e.Id != f.Id))
            ModelState.AddModelError(nameof(f.Code), "This code is already in use.");
        if (!ModelState.IsValid) return View("Edit", f);

        var e = f.Id is int id ? await _db.Employees.FindAsync(id) ?? throw new BusinessRuleException("Employee not found.") : new Employee();
        e.Code = string.IsNullOrWhiteSpace(f.Code) ? (f.Id is null ? await _numbers.NextAsync(DocumentKeys.Employee) : e.Code) : f.Code.Trim();
        e.FullName = f.FullName.Trim();
        e.NationalId = string.IsNullOrWhiteSpace(f.NationalId) ? null : f.NationalId.Trim();
        e.Designation = f.Designation; e.Department = f.Department; e.Phone = f.Phone; e.Email = f.Email; e.Address = f.Address;
        e.JoinDate = f.JoinDate; e.LeaveDate = f.LeaveDate;
        e.BasicSalary = f.BasicSalary; e.Allowances = f.Allowances; e.FixedDeductions = f.FixedDeductions; e.OvertimeRatePerHour = f.OvertimeRatePerHour;
        e.BankAccountNumber = f.BankAccountNumber; e.IsActive = f.IsActive;
        if (f.Id is null) _db.Employees.Add(e);
        await _db.SaveChangesAsync();
        TempData["Success"] = $"{e.FullName} saved.";
        return RedirectToAction(nameof(Details), new { id = e.Id });
    }
}
