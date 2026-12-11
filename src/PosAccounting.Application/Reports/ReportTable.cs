namespace PosAccounting.Application.Reports;

/// <summary>
/// A report as a plain table, so one renderer draws it on screen and the exporters write the
/// same rows to PDF, Excel and CSV. Columns marked <see cref="ReportColumn.Sum"/> get a total row.
/// </summary>
public class ReportTable
{
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public required IReadOnlyList<ReportColumn> Columns { get; init; }
    public List<ReportRow> Rows { get; } = new();
    public List<string> Notes { get; } = new();
    public bool ShowTotals => Columns.Any(c => c.Sum);

    public ReportRow Add(params object?[] cells)
    {
        var row = new ReportRow(cells);
        Rows.Add(row);
        return row;
    }

    public object? TotalFor(int column)
    {
        if (!Columns[column].Sum) return null;
        return Rows.Where(r => r.Style == RowStyle.Normal).Sum(r => r.Cells[column] switch
        {
            decimal d => d,
            int i => i,
            long l => l,
            double x => (decimal)x,
            _ => 0m
        });
    }
}
