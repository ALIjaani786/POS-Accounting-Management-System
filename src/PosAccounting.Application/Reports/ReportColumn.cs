namespace PosAccounting.Application.Reports;

public record ReportColumn(string Header, ColumnFormat Format = ColumnFormat.Text, bool Sum = false);
