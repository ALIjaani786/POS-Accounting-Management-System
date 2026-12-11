namespace PosAccounting.Application.Reports;

/// <summary>The business reports (sales, purchases, stock, parties, expenses, payroll, tax).</summary>
public interface IReportService
{
    IReadOnlyList<ReportDefinition> Definitions { get; }
    Task<ReportTable> RunAsync(string key, ReportFilter filter, CancellationToken ct = default);
}
