using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Reports;
using PosAccounting.Infrastructure.Persistence;
using QuestPDF.Fluent;
using QuestPDF.Helpers;

namespace PosAccounting.Web.Infrastructure;

/// <summary>
/// Writes a <see cref="ReportTable"/> to PDF (QuestPDF), Excel (ClosedXML) or CSV. Every report and
/// financial statement exports through here, so the files always match what is on screen.
/// </summary>
public class ReportExporter
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-PK");
    private readonly AppDbContext _db;

    public ReportExporter(AppDbContext db) => _db = db;

    public static bool IsExport(string? format) => format is "pdf" or "xlsx" or "csv";

    public async Task<FileContentResult> ExportAsync(ReportTable table, string format)
    {
        var business = await _db.BusinessSettings.AsNoTracking().Select(s => s.BusinessName).FirstOrDefaultAsync() ?? "";
        var name = Slug(table.Title) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm");
        return format switch
        {
            "pdf" => new FileContentResult(Pdf(table, business), "application/pdf") { FileDownloadName = name + ".pdf" },
            "xlsx" => new FileContentResult(Excel(table, business), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet") { FileDownloadName = name + ".xlsx" },
            _ => new FileContentResult(Csv(table), "text/csv") { FileDownloadName = name + ".csv" },
        };
    }

    public static string Format(object? value, ColumnFormat format) => value switch
    {
        null => "",
        decimal d when format == ColumnFormat.Money => d < 0 ? "(" + Math.Abs(d).ToString("N2", Culture) + ")" : d.ToString("N2", Culture),
        decimal d when format == ColumnFormat.Quantity => d.ToString("#,0.###", Culture),
        decimal d when format == ColumnFormat.Percent => d.ToString("N1", Culture) + "%",
        decimal d => d.ToString("N2", Culture),
        int i => i.ToString("N0", Culture),
        DateOnly x => x.ToString("dd MMM yyyy", Culture),
        DateTime x => x.ToString(x.TimeOfDay == TimeSpan.Zero ? "dd MMM yyyy" : "dd MMM yyyy HH:mm", Culture),
        _ => value.ToString() ?? ""
    };

    // ------------------------------------------------------------------ CSV

    private static byte[] Csv(ReportTable t)
    {
        var sb = new StringBuilder();
        static string Esc(string s) => s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        static string Raw(object? v) => v switch
        {
            null => "",
            decimal d => d.ToString(CultureInfo.InvariantCulture),
            DateOnly x => x.ToString("yyyy-MM-dd"),
            DateTime x => x.ToString("yyyy-MM-dd HH:mm"),
            _ => v.ToString() ?? ""
        };
        sb.AppendLine(string.Join(",", t.Columns.Select(c => Esc(c.Header))));
        foreach (var r in t.Rows)
            sb.AppendLine(string.Join(",", r.Cells.Select((v, i) => Esc((i == 0 && r.Indent > 0 ? new string(' ', r.Indent * 2) : "") + Raw(v)))));
        if (t.ShowTotals)
            sb.AppendLine(string.Join(",", t.Columns.Select((_, i) => i == 0 ? "Total" : Raw(t.TotalFor(i)))));
        // UTF-8 with BOM so Excel shows "Rs" and Urdu names correctly.
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    // ------------------------------------------------------------------ Excel

    private static byte[] Excel(ReportTable t, string business)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(Truncate(t.Title, 31));
        var row = 1;
        ws.Cell(row, 1).Value = business;
        ws.Cell(row, 1).Style.Font.Bold = true;
        row++;
        ws.Cell(row, 1).Value = t.Title;
        ws.Cell(row, 1).Style.Font.FontSize = 14;
        ws.Cell(row, 1).Style.Font.Bold = true;
        row++;
        if (t.Subtitle is not null) { ws.Cell(row, 1).Value = t.Subtitle; row++; }
        row++;
        var headerRow = row;
        for (var c = 0; c < t.Columns.Count; c++)
        {
            var cell = ws.Cell(row, c + 1);
            cell.Value = t.Columns[c].Header;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E9EEF6");
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            if (IsNumeric(t.Columns[c].Format)) cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }
        row++;
        var first = row;
        foreach (var r in t.Rows)
        {
            for (var c = 0; c < t.Columns.Count; c++) SetCell(ws.Cell(row, c + 1), r.Cells.ElementAtOrDefault(c), t.Columns[c].Format);
            if (r.Indent > 0) ws.Cell(row, 1).Style.Alignment.Indent = r.Indent;
            if (r.Style != RowStyle.Normal) ws.Row(row).Style.Font.Bold = true;
            if (r.Style == RowStyle.Total) ws.Range(row, 1, row, t.Columns.Count).Style.Border.TopBorder = XLBorderStyleValues.Thin;
            row++;
        }
        if (t.ShowTotals)
        {
            ws.Cell(row, 1).Value = "Total";
            for (var c = 1; c < t.Columns.Count; c++)
            {
                if (!t.Columns[c].Sum) continue;
                var col = ws.Column(c + 1).ColumnLetter();
                // A live formula, so the total stays right if someone edits the sheet. Only normal rows are summed.
                var normal = t.Rows.Select((r, i) => (r, i)).Where(x => x.r.Style == RowStyle.Normal).Select(x => $"{col}{first + x.i}").ToList();
                ws.Cell(row, c + 1).FormulaA1 = normal.Count == 0 ? "0" : normal.Count == t.Rows.Count ? $"SUM({col}{first}:{col}{row - 1})" : $"SUM({string.Join(",", normal.Take(250))})";
                ws.Cell(row, c + 1).Style.NumberFormat.Format = NumberFormat(t.Columns[c].Format);
            }
            ws.Row(row).Style.Font.Bold = true;
            ws.Range(row, 1, row, t.Columns.Count).Style.Border.TopBorder = XLBorderStyleValues.Double;
            row++;
        }
        foreach (var n in t.Notes) { row++; ws.Cell(row, 1).Value = n; ws.Cell(row, 1).Style.Font.Italic = true; }
        ws.SheetView.FreezeRows(headerRow);
        ws.Columns().AdjustToContents(8, 60);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void SetCell(IXLCell cell, object? v, ColumnFormat f)
    {
        switch (v)
        {
            case null: return;
            case decimal d: cell.Value = d; cell.Style.NumberFormat.Format = NumberFormat(f); break;
            case int i: cell.Value = i; break;
            case DateOnly x: cell.Value = x.ToDateTime(TimeOnly.MinValue); cell.Style.DateFormat.Format = "dd mmm yyyy"; break;
            case DateTime x: cell.Value = x; cell.Style.DateFormat.Format = x.TimeOfDay == TimeSpan.Zero ? "dd mmm yyyy" : "dd mmm yyyy hh:mm"; break;
            default: cell.Value = v.ToString(); break;
        }
    }

    private static string NumberFormat(ColumnFormat f) => f switch
    {
        ColumnFormat.Money => "#,##0.00;(#,##0.00);-",
        ColumnFormat.Quantity => "#,##0.###",
        ColumnFormat.Percent => "0.0\"%\"",
        ColumnFormat.Integer => "#,##0",
        _ => "General"
    };

    // ------------------------------------------------------------------ PDF

    private static byte[] Pdf(ReportTable t, string business)
    {
        var wide = t.Columns.Count > 6;
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(wide ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(28);
            page.DefaultTextStyle(x => x.FontSize(wide ? 8 : 9));
            page.Header().Column(col =>
            {
                col.Item().Text(business).SemiBold().FontSize(11);
                col.Item().Text(t.Title).Bold().FontSize(15);
                if (t.Subtitle is not null) col.Item().Text(t.Subtitle).FontColor(Colors.Grey.Darken1);
                col.Item().PaddingBottom(6);
            });
            page.Content().Column(col =>
            {
                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd =>
                    {
                        for (var c = 0; c < t.Columns.Count; c++)
                        {
                            if (c == 0 || t.Columns[c].Format == ColumnFormat.Text) cd.RelativeColumn(c == 0 ? 3 : 2);
                            else cd.RelativeColumn(1.4f);
                        }
                    });
                    table.Header(h =>
                    {
                        for (var c = 0; c < t.Columns.Count; c++)
                        {
                            var cell = h.Cell().Background(Colors.Grey.Lighten3).BorderBottom(1).BorderColor(Colors.Grey.Medium).Padding(3);
                            var text = IsNumeric(t.Columns[c].Format) ? cell.AlignRight().Text(t.Columns[c].Header) : cell.Text(t.Columns[c].Header);
                            text.SemiBold();
                        }
                    });
                    foreach (var r in t.Rows)
                    {
                        for (var c = 0; c < t.Columns.Count; c++)
                        {
                            var cell = table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(2).PaddingHorizontal(3);
                            if (r.Style == RowStyle.Total) cell = cell.BorderTop(1).BorderColor(Colors.Grey.Darken1);
                            if (c == 0 && r.Indent > 0) cell = cell.PaddingLeft(3 + r.Indent * 10);
                            var s = Format(r.Cells.ElementAtOrDefault(c), t.Columns[c].Format);
                            var text = IsNumeric(t.Columns[c].Format) ? cell.AlignRight().Text(s) : cell.Text(s);
                            if (r.Style != RowStyle.Normal) text.SemiBold();
                        }
                    }
                    if (t.ShowTotals)
                    {
                        for (var c = 0; c < t.Columns.Count; c++)
                        {
                            var cell = table.Cell().BorderTop(1).BorderColor(Colors.Grey.Darken1).Padding(3);
                            var s = c == 0 ? "Total" : Format(t.TotalFor(c), t.Columns[c].Format);
                            (IsNumeric(t.Columns[c].Format) ? cell.AlignRight().Text(s) : cell.Text(s)).Bold();
                        }
                    }
                });
                foreach (var n in t.Notes) col.Item().PaddingTop(6).Text(n).Italic().FontColor(Colors.Grey.Darken1);
            });
            page.Footer().Row(r =>
            {
                r.RelativeItem().Text($"Printed {DateTime.Now:dd MMM yyyy HH:mm}").FontColor(Colors.Grey.Darken1);
                r.RelativeItem().AlignRight().Text(x =>
                {
                    x.Span("Page ");
                    x.CurrentPageNumber();
                    x.Span(" of ");
                    x.TotalPages();
                });
            });
        })).GeneratePdf();
    }

    private static bool IsNumeric(ColumnFormat f) => f is ColumnFormat.Money or ColumnFormat.Quantity or ColumnFormat.Integer or ColumnFormat.Percent;

    private static string Slug(string s) => new string(s.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-').Replace("--", "-");

    private static string Truncate(string s, int max)
    {
        var clean = new string(s.Where(ch => !"[]:*?/\\".Contains(ch)).ToArray());
        return clean.Length <= max ? clean : clean[..max];
    }
}
