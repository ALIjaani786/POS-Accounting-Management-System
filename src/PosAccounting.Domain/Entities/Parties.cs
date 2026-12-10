using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>
/// A customer. The outstanding balance is not stored: it is the sum of posted Accounts Receivable
/// lines tagged with this customer, so it always reconciles to the control account.
/// </summary>
public class Customer : BaseEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? TaxNumber { get; set; }
    public decimal CreditLimit { get; set; }
    public bool IsWalkIn { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
}

/// <summary>A supplier. The payable balance comes from posted Accounts Payable lines tagged with this supplier.</summary>
public class Supplier : BaseEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? TaxNumber { get; set; }
    public int PaymentTermsDays { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
}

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

public class Attendance : BaseEntity
{
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public DateOnly Date { get; set; }
    public AttendanceStatus Status { get; set; }
    public TimeOnly? CheckIn { get; set; }
    public TimeOnly? CheckOut { get; set; }
    public decimal OvertimeHours { get; set; }
    public string? Notes { get; set; }
}
