using PosAccounting.Application.Accounting;
using PosAccounting.Application.Reports;

namespace PosAccounting.Web.Infrastructure;

/// <summary>Turns the financial statements into report tables for the screen and the exports.</summary>
public static class StatementTables
{
    private static string D(DateOnly d) => d.ToString("dd MMM yyyy");

    public static ReportTable TrialBalance(TrialBalance tb, Func<int, string> ledgerLink)
    {
        var t = new ReportTable
        {
            Title = "Trial Balance",
            Subtitle = "As at " + D(tb.AsOf),
            Columns = new[]
            {
                new ReportColumn("Code"), new ReportColumn("Account"), new ReportColumn("Type"),
                new ReportColumn("Debit", ColumnFormat.Money, true), new ReportColumn("Credit", ColumnFormat.Money, true)
            }
        };
        foreach (var r in tb.Rows)
            t.Rows.Add(new ReportRow(new object?[] { r.Code, r.Name, r.Type.ToString(), r.Debit == 0 ? null : r.Debit, r.Credit == 0 ? null : r.Credit }, Link: ledgerLink(r.AccountId)));
        t.Notes.Add(tb.IsBalanced
            ? "Total debits equal total credits."
            : $"Out of balance by {Math.Abs(tb.TotalDebit - tb.TotalCredit):N2}. Check for entries posted outside the application.");
        return t;
    }

    public static ReportTable Statement(string title, string subtitle, IReadOnlyList<StatementLine> lines, string? currentHeader,
        string? compareHeader, Func<int, string>? ledgerLink)
    {
        var cols = new List<ReportColumn> { new("Account"), new(currentHeader ?? "Amount", ColumnFormat.Money) };
        if (compareHeader is not null) cols.Add(new ReportColumn(compareHeader, ColumnFormat.Money));
        var t = new ReportTable { Title = title, Subtitle = subtitle, Columns = cols };
        foreach (var l in lines)
        {
            var cells = new List<object?> { l.Label, l.Amount };
            if (compareHeader is not null) cells.Add(l.Kind == StatementLineKind.Header ? null : l.Comparative);
            var style = l.Kind switch
            {
                StatementLineKind.Header => RowStyle.Header,
                StatementLineKind.Subtotal => RowStyle.Subtotal,
                StatementLineKind.Total => RowStyle.Total,
                _ => RowStyle.Normal
            };
            t.Rows.Add(new ReportRow(cells, style, l.AccountId is int id && ledgerLink is not null ? ledgerLink(id) : null, l.Indent));
        }
        return t;
    }

    public static ReportTable ProfitAndLoss(ProfitAndLoss p, Func<int, string> ledgerLink)
    {
        var cmp = p.CompareFrom is DateOnly cf && p.CompareTo is DateOnly ct ? $"{D(cf)} to {D(ct)}" : null;
        return Statement("Profit and Loss Statement", $"For the period {D(p.From)} to {D(p.To)}", p.Lines,
            cmp is null ? "Amount" : $"{D(p.From)} to {D(p.To)}", cmp, ledgerLink);
    }

    public static ReportTable BalanceSheet(BalanceSheet b, Func<int, string> ledgerLink)
    {
        var t = Statement("Balance Sheet", "As at " + D(b.AsOf), b.Lines, b.CompareAsOf is null ? "Amount" : D(b.AsOf),
            b.CompareAsOf is DateOnly c ? D(c) : null, ledgerLink);
        t.Notes.Add(b.IsBalanced
            ? "Assets equal liabilities plus equity."
            : $"Not balanced: assets differ from liabilities plus equity by {b.Difference:N2}.");
        t.Notes.AddRange(b.Diagnostics);
        return t;
    }

    public static ReportTable CashFlow(CashFlowStatement c, Func<int, string> ledgerLink)
    {
        var t = Statement("Cash Flow Statement", $"For the period {D(c.From)} to {D(c.To)} (direct method)", c.Lines, null, null, ledgerLink);
        t.Notes.Add(c.Reconciles
            ? "Opening cash plus the net change equals the cash and bank balances at the end of the period."
            : "Opening cash plus the net change does not equal the closing balance. Check the cash and bank account setup.");
        return t;
    }
}
