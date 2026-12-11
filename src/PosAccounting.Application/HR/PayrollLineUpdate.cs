namespace PosAccounting.Application.HR;

/// <summary>Changes the accountant can make to one employee's line before the payroll is processed.</summary>
public record PayrollLineUpdate(int PayrollDetailId, decimal Allowances, decimal OvertimeHours, decimal Deductions, string? Notes);
