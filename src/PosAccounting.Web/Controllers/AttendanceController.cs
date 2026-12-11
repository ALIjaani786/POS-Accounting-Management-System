using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

/// <summary>Daily attendance sheet. Absences and half days reduce pay; overtime hours are paid at each employee's rate.</summary>
[HasPermission(Permissions.EmployeesView)]
public class AttendanceController : Controller
{
    private readonly AppDbContext _db;

    public AttendanceController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(DateOnly? date)
    {
        var d = date ?? DateOnly.FromDateTime(DateTime.Today);
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => e.IsActive && e.JoinDate <= d && (e.LeaveDate == null || e.LeaveDate >= d))
            .OrderBy(e => e.FullName).ToListAsync();
        var saved = await _db.Attendance.AsNoTracking().Where(a => a.Date == d).ToDictionaryAsync(a => a.EmployeeId);
        var rows = employees.Select(e => saved.TryGetValue(e.Id, out var a)
            ? new AttendanceRow { EmployeeId = e.Id, Name = e.FullName, Code = e.Code, Status = a.Status, CheckIn = a.CheckIn, CheckOut = a.CheckOut, OvertimeHours = a.OvertimeHours, Notes = a.Notes, Saved = true }
            : new AttendanceRow { EmployeeId = e.Id, Name = e.FullName, Code = e.Code }).ToList();
        ViewBag.Date = d;
        ViewBag.Locked = await _db.PayrollRuns.AnyAsync(p => p.Year == d.Year && p.Month == d.Month && p.Status != PayrollStatus.Draft);
        return View(rows);
    }

    [HasPermission(Permissions.EmployeesManage), HttpPost]
    public async Task<IActionResult> Save(DateOnly date, List<AttendanceRow> rows)
    {
        if (await _db.PayrollRuns.AnyAsync(p => p.Year == date.Year && p.Month == date.Month && p.Status != PayrollStatus.Draft))
            throw new BusinessRuleException("Payroll for this month has been processed, so its attendance can no longer change.");
        var existing = await _db.Attendance.Where(a => a.Date == date).ToDictionaryAsync(a => a.EmployeeId);
        foreach (var r in rows)
        {
            if (r.OvertimeHours < 0 || r.OvertimeHours > 24) throw new BusinessRuleException("Overtime must be between 0 and 24 hours.");
            if (r.CheckIn is TimeOnly i && r.CheckOut is TimeOnly o && o < i) throw new BusinessRuleException($"Check-out is before check-in for {r.Name}.");
            if (!existing.TryGetValue(r.EmployeeId, out var a))
            {
                a = new Attendance { EmployeeId = r.EmployeeId, Date = date };
                _db.Attendance.Add(a);
            }
            a.Status = r.Status; a.CheckIn = r.CheckIn; a.CheckOut = r.CheckOut; a.OvertimeHours = r.OvertimeHours;
            a.Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim();
        }
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Attendance for {date:dd MMM yyyy} saved.";
        return RedirectToAction(nameof(Index), new { date = date.ToString("yyyy-MM-dd") });
    }

    /// <summary>Monthly summary: days present, absent, on leave and overtime per employee.</summary>
    public async Task<IActionResult> Summary(int? year, int? month)
    {
        var y = year ?? DateTime.Today.Year; var m = month ?? DateTime.Today.Month;
        var start = new DateOnly(y, m, 1); var end = start.AddMonths(1).AddDays(-1);
        var data = await _db.Attendance.AsNoTracking().Where(a => a.Date >= start && a.Date <= end)
            .GroupBy(a => new { a.EmployeeId, a.Employee!.FullName, a.Employee.Code })
            .OrderBy(g => g.Key.FullName)
            .Select(g => new AttendanceSummaryRow(g.Key.EmployeeId, g.Key.Code, g.Key.FullName,
                g.Count(x => x.Status == AttendanceStatus.Present), g.Count(x => x.Status == AttendanceStatus.Absent),
                g.Count(x => x.Status == AttendanceStatus.Leave), g.Count(x => x.Status == AttendanceStatus.HalfDay),
                g.Count(x => x.Status == AttendanceStatus.Holiday), g.Sum(x => x.OvertimeHours)))
            .ToListAsync();
        ViewBag.Year = y; ViewBag.Month = m;
        return View(data);
    }
}

public record AttendanceSummaryRow(int EmployeeId, string Code, string Name, int Present, int Absent, int Leave, int HalfDay, int Holiday, decimal Overtime);
