using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class Employee : BaseEntity
{
    public string Code { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? NationalId { get; set; }
    public string? Designation { get; set; }
    public string? Department { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public DateOnly JoinDate { get; set; }
    public DateOnly? LeaveDate { get; set; }
    public decimal BasicSalary { get; set; }
    public decimal Allowances { get; set; }
    /// <summary>Fixed monthly deductions (e.g. loan instalment). Variable deductions are entered per payroll.</summary>
    public decimal FixedDeductions { get; set; }
    public decimal OvertimeRatePerHour { get; set; }
    public string? BankAccountNumber { get; set; }
    /// <summary>Optional link to a login account.</summary>
    public string? UserId { get; set; }
    public bool IsActive { get; set; } = true;
}
