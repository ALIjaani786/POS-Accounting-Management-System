using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Reports;
using PosAccounting.Application.Security;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.ReportsView)]
public class ReportsController : Controller
{
    private readonly IReportService _reports;
    private readonly ReportExporter _exporter;
    private readonly AppDbContext _db;

    public ReportsController(IReportService reports, ReportExporter exporter, AppDbContext db)
    {
        _reports = reports;
        _exporter = exporter;
        _db = db;
    }

    public IActionResult Index() => View(_reports.Definitions);

    public async Task<IActionResult> Show(string id, DateOnly? from, DateOnly? to, int? warehouseId, int? categoryId, string? format)
    {
        var def = _reports.Definitions.FirstOrDefault(d => d.Key == id);
        if (def is null) return NotFound();
        var end = to ?? DateOnly.FromDateTime(DateTime.Today);
        var start = from ?? new DateOnly(end.Year, end.Month, 1);
        var table = await _reports.RunAsync(id, new ReportFilter(start, end, warehouseId, categoryId));
        if (ReportExporter.IsExport(format)) return await _exporter.ExportAsync(table, format!);
        ViewBag.Def = def; ViewBag.From = start; ViewBag.To = end;
        ViewBag.Warehouses = new SelectList(await _db.Warehouses.OrderBy(w => w.Name).ToListAsync(), "Id", "Name", warehouseId);
        ViewBag.Categories = new SelectList(await _db.Categories.OrderBy(c => c.Name).ToListAsync(), "Id", "Name", categoryId);
        return View(table);
    }
}
