using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Common;
using PosAccounting.Application.HR;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

/// <summary>
/// Monthly payroll.
/// <list type="bullet">
/// <item>Basic salary is paid per calendar day: days before joining, after leaving and days marked Absent
/// are not paid (a half day counts as half). Days with no attendance record count as worked.</item>
/// <item>Allowances are paid for the days employed. Overtime = attendance overtime hours × the employee's hourly rate.</item>
/// <item>Deductions start at the employee's fixed monthly deductions and can be changed before processing.</item>
/// </list>
/// Processing posts: Dr Salary Expense (gross); Cr Outstanding Salaries (net, per employee); Cr Payroll Deductions Payable.
/// Paying posts: Dr Outstanding Salaries (per employee); Cr Cash or Bank.
/// </summary>
public class PayrollService : IPayrollService
{
    private readonly AppDbContext _db;
    private readonly IJournalPostingService _journals;
    private readonly IDocumentNumberService _numbers;

    public PayrollService(AppDbContext db, IJournalPostingService journals, IDocumentNumberService numbers)
    {
        _db = db;
        _journals = journals;
        _numbers = numbers;
    }

    public async Task<int> GenerateAsync(int year, int month, CancellationToken ct = default)
    {
        if (month is < 1 or > 12 || year is < 2000 or > 2100) throw new BusinessRuleException("Choose a valid month.");
        if (await _db.PayrollRuns.AnyAsync(p => p.Year == year && p.Month == month, ct))
            throw new BusinessRuleException($"A payroll for {new DateTime(year, month, 1):MMMM yyyy} already exists. Open it, or delete the draft and generate again.");

        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1).AddDays(-1);
        var daysInMonth = end.Day;
        var employees = await _db.Employees.AsNoTracking()
            .Where(e => e.IsActive && e.JoinDate <= end && (e.LeaveDate == null || e.LeaveDate >= start))
            .OrderBy(e => e.Code).ToListAsync(ct);
        if (employees.Count == 0) throw new BusinessRuleException("There are no active employees for that month.");
        var ids = employees.Select(e => e.Id).ToList();
        var attendance = await _db.Attendance.AsNoTracking()
            .Where(a => ids.Contains(a.EmployeeId) && a.Date >= start && a.Date <= end)
            .ToListAsync(ct);

        var run = new PayrollRun
        {
            PayrollNumber = await _numbers.NextAsync(DocumentKeys.Payroll, ct),
            Year = year,
            Month = month,
            PeriodStart = start,
            PeriodEnd = end,
            Status = PayrollStatus.Draft
        };
        foreach (var e in employees)
        {
            var from = e.JoinDate > start ? e.JoinDate : start;
            var to = e.LeaveDate is DateOnly l && l < end ? l : end;
            var employedDays = to.DayNumber - from.DayNumber + 1;
            var mine = attendance.Where(a => a.EmployeeId == e.Id && a.Date >= from && a.Date <= to).ToList();
            var absent = mine.Count(a => a.Status == AttendanceStatus.Absent);
            var half = mine.Count(a => a.Status == AttendanceStatus.HalfDay);
            var unpaidDays = absent + half * 0.5m;
            var paidDays = Math.Max(0, employedDays - unpaidDays);

            var basic = paidDays == daysInMonth ? e.BasicSalary : MoneyMath.R2(e.BasicSalary / daysInMonth * paidDays);
            var allowances = employedDays == daysInMonth ? e.Allowances : MoneyMath.R2(e.Allowances / daysInMonth * employedDays);
            var otHours = mine.Sum(a => a.OvertimeHours);
            var notes = new List<string>();
            if (employedDays < daysInMonth) notes.Add($"employed {employedDays} of {daysInMonth} days");
            if (absent > 0) notes.Add($"{absent} day(s) absent");
            if (half > 0) notes.Add($"{half} half day(s)");
            run.Details.Add(Calculate(new PayrollDetail
            {
                EmployeeId = e.Id,
                DaysPresent = employedDays - absent,
                DaysAbsent = absent,
                BasicSalary = basic,
                Allowances = allowances,
                OvertimeHours = otHours,
                Deductions = e.FixedDeductions,
                Notes = notes.Count == 0 ? null : string.Join(", ", notes)
            }, e.OvertimeRatePerHour));
        }
        Totals(run);
        _db.PayrollRuns.Add(run);
        await _db.SaveChangesAsync(ct);
        return run.Id;
    }

    public async Task UpdateLinesAsync(int payrollRunId, IReadOnlyList<PayrollLineUpdate> lines, CancellationToken ct = default)
    {
        var run = await LoadAsync(payrollRunId, ct);
        if (run.Status != PayrollStatus.Draft) throw new BusinessRuleException($"{run.PayrollNumber} has been processed and can no longer be changed.");
        foreach (var u in lines)
        {
            var d = run.Details.FirstOrDefault(x => x.Id == u.PayrollDetailId)
                    ?? throw new BusinessRuleException("A payroll line was not found. Reload the page.");
            if (u.Allowances < 0 || u.OvertimeHours < 0 || u.Deductions < 0)
                throw new BusinessRuleException($"Amounts for {d.Employee!.FullName} cannot be negative.");
            d.Allowances = MoneyMath.R2(u.Allowances);
            d.OvertimeHours = Math.Round(u.OvertimeHours, 2);
            d.Deductions = MoneyMath.R2(u.Deductions);
            d.Notes = string.IsNullOrWhiteSpace(u.Notes) ? null : u.Notes.Trim();
            Calculate(d, d.Employee!.OvertimeRatePerHour);
        }
        Totals(run);
        await _db.SaveChangesAsync(ct);
    }

    public async Task ProcessAsync(int payrollRunId, CancellationToken ct = default)
    {
        var run = await LoadAsync(payrollRunId, ct);
        if (run.Status != PayrollStatus.Draft) throw new BusinessRuleException($"{run.PayrollNumber} is already {run.Status}.");
        if (run.TotalGross <= 0) throw new BusinessRuleException("The payroll total is zero, so there is nothing to post.");
        var expense = await _journals.GetSystemAccountIdAsync(SystemAccounts.SalaryExpense, ct);
        var payable = await _journals.GetSystemAccountIdAsync(SystemAccounts.SalariesPayable, ct);
        var deductions = await _journals.GetSystemAccountIdAsync(SystemAccounts.PayrollDeductionsPayable, ct);

        var lines = new List<JournalLineRequest>();
        foreach (var d in run.Details.Where(d => d.GrossPay > 0))
            lines.Add(new JournalLineRequest(expense, d.GrossPay, 0, $"Salary {d.Employee!.FullName}", EmployeeId: d.EmployeeId));
        foreach (var d in run.Details.Where(d => d.NetPay > 0))
            lines.Add(new JournalLineRequest(payable, 0, d.NetPay, $"Net salary {d.Employee!.FullName}", EmployeeId: d.EmployeeId));
        if (run.TotalDeductions > 0)
            lines.Add(new JournalLineRequest(deductions, 0, run.TotalDeductions, "Payroll deductions"));

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var entry = await _journals.PostAsync(new JournalEntryRequest(run.PeriodEnd,
            $"Payroll {run.PayrollNumber} for {new DateTime(run.Year, run.Month, 1):MMMM yyyy}", lines,
            JournalSourceType.Payroll, run.Id, run.PayrollNumber), ct);
        run.JournalEntryId = entry.Id;
        run.Status = PayrollStatus.Processed;
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task PayAsync(int payrollRunId, int paymentAccountId, DateOnly paidDate, CancellationToken ct = default)
    {
        var run = await LoadAsync(payrollRunId, ct);
        if (run.Status != PayrollStatus.Processed)
            throw new BusinessRuleException(run.Status == PayrollStatus.Paid ? $"{run.PayrollNumber} has already been paid." : "Process the payroll before paying it.");
        if (paidDate < run.PeriodStart) throw new BusinessRuleException("The payment date cannot be before the payroll month.");
        var account = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == paymentAccountId, ct);
        if (account is null || !account.IsCashOrBank || account.IsGroup || !account.IsActive)
            throw new BusinessRuleException("Choose an active cash or bank account to pay from.");
        var payable = await _journals.GetSystemAccountIdAsync(SystemAccounts.SalariesPayable, ct);

        var lines = run.Details.Where(d => d.NetPay > 0)
            .Select(d => new JournalLineRequest(payable, d.NetPay, 0, $"Salary paid {d.Employee!.FullName}", EmployeeId: d.EmployeeId))
            .ToList();
        lines.Add(new JournalLineRequest(paymentAccountId, 0, run.TotalNet, $"Salaries {run.PayrollNumber}"));

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var entry = await _journals.PostAsync(new JournalEntryRequest(paidDate,
            $"Salary payment {run.PayrollNumber} for {new DateTime(run.Year, run.Month, 1):MMMM yyyy}", lines,
            JournalSourceType.PayrollPayment, run.Id, run.PayrollNumber), ct);
        run.PaymentJournalEntryId = entry.Id;
        run.PaymentAccountId = paymentAccountId;
        run.PaidDate = paidDate;
        run.Status = PayrollStatus.Paid;
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task DeleteDraftAsync(int payrollRunId, CancellationToken ct = default)
    {
        var run = await LoadAsync(payrollRunId, ct);
        if (run.Status != PayrollStatus.Draft) throw new BusinessRuleException("Only a draft payroll can be deleted.");
        _db.PayrollRuns.Remove(run);
        await _db.SaveChangesAsync(ct);
    }

    private static PayrollDetail Calculate(PayrollDetail d, decimal overtimeRate)
    {
        d.OvertimeAmount = MoneyMath.R2(d.OvertimeHours * overtimeRate);
        d.GrossPay = d.BasicSalary + d.Allowances + d.OvertimeAmount;
        if (d.Deductions > d.GrossPay) d.Deductions = d.GrossPay;
        d.NetPay = d.GrossPay - d.Deductions;
        return d;
    }

    private static void Totals(PayrollRun run)
    {
        run.TotalGross = run.Details.Sum(d => d.GrossPay);
        run.TotalDeductions = run.Details.Sum(d => d.Deductions);
        run.TotalNet = run.TotalGross - run.TotalDeductions;
    }

    private async Task<PayrollRun> LoadAsync(int id, CancellationToken ct)
        => await _db.PayrollRuns.Include(p => p.Details).ThenInclude(d => d.Employee)
               .FirstOrDefaultAsync(p => p.Id == id, ct)
           ?? throw new BusinessRuleException("Payroll not found.");
}
