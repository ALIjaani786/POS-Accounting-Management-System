using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Security;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.AuditLogView)]
public class AuditLogController : Controller
{
    private readonly AppDbContext _db;
    public AuditLogController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, string? user, string? entity, int page = 1)
    {
        const int pageSize = 50;
        var q = _db.AuditLogs.AsNoTracking();
        if (from is not null) q = q.Where(a => a.Timestamp >= from.Value.ToDateTime(TimeOnly.MinValue));
        if (to is not null) q = q.Where(a => a.Timestamp < to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
        if (!string.IsNullOrWhiteSpace(user)) q = q.Where(a => a.UserName!.Contains(user));
        if (!string.IsNullOrWhiteSpace(entity)) q = q.Where(a => a.EntityName == entity);

        page = Math.Max(1, page);
        ViewBag.Total = await q.CountAsync();
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.From = from; ViewBag.To = to; ViewBag.User = user; ViewBag.Entity = entity;
        ViewBag.Entities = await _db.AuditLogs.Select(a => a.EntityName).Distinct().OrderBy(x => x).ToListAsync();
        return View(await q.OrderByDescending(a => a.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }
}
