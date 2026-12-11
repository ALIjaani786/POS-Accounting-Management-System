using System.ComponentModel.DataAnnotations;

namespace PosAccounting.Web.Models;

public class EmployeeForm
{
    public int? Id { get; set; }
    [StringLength(20)] public string? Code { get; set; }
    [Required, StringLength(150), Display(Name = "Full name")] public string FullName { get; set; } = "";
    [StringLength(20), Display(Name = "CNIC / national ID")] public string? NationalId { get; set; }
    [StringLength(100)] public string? Designation { get; set; }
    [StringLength(100)] public string? Department { get; set; }
    [StringLength(30)] public string? Phone { get; set; }
    [EmailAddress, StringLength(150)] public string? Email { get; set; }
    [StringLength(300)] public string? Address { get; set; }
    [Display(Name = "Joining date")] public DateOnly JoinDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    [Display(Name = "Leaving date")] public DateOnly? LeaveDate { get; set; }
    [Range(0, 99999999), Display(Name = "Basic salary (monthly)")] public decimal BasicSalary { get; set; }
    [Range(0, 99999999), Display(Name = "Allowances (monthly)")] public decimal Allowances { get; set; }
    [Range(0, 99999999), Display(Name = "Fixed deductions (monthly)")] public decimal FixedDeductions { get; set; }
    [Range(0, 999999), Display(Name = "Overtime rate per hour")] public decimal OvertimeRatePerHour { get; set; }
    [StringLength(50), Display(Name = "Bank account number")] public string? BankAccountNumber { get; set; }
    [Display(Name = "Active")] public bool IsActive { get; set; } = true;
}

public class AttendanceRow
{
    public int EmployeeId { get; set; }
    public string? Name { get; set; }
    public string? Code { get; set; }
    public PosAccounting.Domain.Enums.AttendanceStatus Status { get; set; } = PosAccounting.Domain.Enums.AttendanceStatus.Present;
    public TimeOnly? CheckIn { get; set; }
    public TimeOnly? CheckOut { get; set; }
    public decimal OvertimeHours { get; set; }
    public string? Notes { get; set; }
    public bool Saved { get; set; }
}
