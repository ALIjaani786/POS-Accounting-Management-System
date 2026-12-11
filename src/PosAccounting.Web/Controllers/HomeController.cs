using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PosAccounting.Application.Dashboard;
using PosAccounting.Application.Security;
using PosAccounting.Web.Infrastructure;

namespace PosAccounting.Web.Controllers;

public class HomeController : Controller
{
    private readonly IDashboardService _dashboard;
    private readonly IPermissionService _permissions;

    public HomeController(IDashboardService dashboard, IPermissionService permissions)
    {
        _dashboard = dashboard;
        _permissions = permissions;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await _permissions.HasAsync(User, Permissions.DashboardView))
            return View("Welcome");

        var today = DateOnly.FromDateTime(DateTime.Now);
        ViewBag.Stats = await _dashboard.GetStatsAsync(today, ct);
        ViewBag.Recent = await _dashboard.GetRecentJournalsAsync(8, ct);
        ViewBag.LowStock = await _dashboard.GetLowStockAsync(8, ct);
        ViewBag.Charts = await _dashboard.GetChartsAsync(today, ct);
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new Models.ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
