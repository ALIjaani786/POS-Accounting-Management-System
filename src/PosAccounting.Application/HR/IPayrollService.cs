namespace PosAccounting.Application.HR;

/// <summary>
/// Monthly payroll. Generating builds a draft from each active employee's salary and that month's
/// attendance. Processing posts the salary expense and what is owed to staff; paying settles it
/// from cash or bank.
/// </summary>
public interface IPayrollService
{
    Task<int> GenerateAsync(int year, int month, CancellationToken ct = default);
    Task UpdateLinesAsync(int payrollRunId, IReadOnlyList<PayrollLineUpdate> lines, CancellationToken ct = default);
    Task ProcessAsync(int payrollRunId, CancellationToken ct = default);
    Task PayAsync(int payrollRunId, int paymentAccountId, DateOnly paidDate, CancellationToken ct = default);
    Task DeleteDraftAsync(int payrollRunId, CancellationToken ct = default);
}
