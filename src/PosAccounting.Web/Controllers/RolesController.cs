using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Entities;
using PosAccounting.Infrastructure.Identity;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

[HasPermission(PosAccounting.Application.Security.Permissions.RolesManage)]
public class RolesController : Controller
{
    private readonly AppDbContext _db;
    private readonly RoleManager<ApplicationRole> _roles;
    private readonly IPermissionService _permissions;

    public RolesController(AppDbContext db, RoleManager<ApplicationRole> roles, IPermissionService permissions)
    {
        _db = db;
        _roles = roles;
        _permissions = permissions;
    }

    public async Task<IActionResult> Index()
    {
        var list = await _db.Roles.OrderBy(r => r.Name).Select(r => new RoleListItem
        {
            Id = r.Id,
            Name = r.Name!,
            Description = r.Description,
            IsSystem = r.IsSystem,
            Users = _db.UserRoles.Count(ur => ur.RoleId == r.Id),
            Permissions = _db.RolePermissions.Count(rp => rp.RoleId == r.Id)
        }).ToListAsync();
        return View(list);
    }

    [HttpGet]
    public IActionResult Create() => View("Edit", new RoleEditViewModel());

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var r = await _roles.FindByIdAsync(id);
        if (r is null) return NotFound();
        return View(new RoleEditViewModel { Id = r.Id, Name = r.Name!, Description = r.Description });
    }

    [HttpPost]
    public async Task<IActionResult> Save(RoleEditViewModel model)
    {
        if (!ModelState.IsValid) return View("Edit", model);
        IdentityResult result;
        if (string.IsNullOrEmpty(model.Id))
        {
            result = await _roles.CreateAsync(new ApplicationRole(model.Name.Trim(), model.Description));
        }
        else
        {
            var r = await _roles.FindByIdAsync(model.Id);
            if (r is null) return NotFound();
            if (r.IsSystem && r.Name != model.Name.Trim())
            {
                ModelState.AddModelError(nameof(model.Name), "Built-in roles cannot be renamed.");
                return View("Edit", model);
            }
            r.Name = model.Name.Trim();
            r.Description = model.Description;
            result = await _roles.UpdateAsync(r);
        }
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View("Edit", model);
        }
        TempData["Success"] = $"Role {model.Name} was saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var r = await _roles.FindByIdAsync(id);
        if (r is null) return NotFound();
        if (r.IsSystem)
            TempData["Error"] = "Built-in roles cannot be deleted.";
        else if (await _db.UserRoles.AnyAsync(ur => ur.RoleId == id))
            TempData["Error"] = $"Role {r.Name} still has users. Move them to another role first.";
        else
        {
            await _roles.DeleteAsync(r);
            _permissions.Invalidate();
            TempData["Success"] = $"Role {r.Name} was deleted.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Permissions(string id)
    {
        var role = await _roles.FindByIdAsync(id);
        if (role is null) return NotFound();
        var granted = await _db.RolePermissions.Where(rp => rp.RoleId == id).Select(rp => rp.PermissionId).ToListAsync();
        var all = await _db.Permissions.OrderBy(p => p.Module).ThenBy(p => p.Id).ToListAsync();
        return View(new RolePermissionsViewModel
        {
            RoleId = role.Id,
            RoleName = role.Name!,
            IsAdministrator = role.Name == AppRoles.Administrator,
            Groups = all.GroupBy(p => p.Module)
                .Select(g => new PermissionGroup(g.Key, g.Select(p => new PermissionOption(p.Id, p.Code, p.Name, granted.Contains(p.Id))).ToList()))
                .ToList()
        });
    }

    [HttpPost]
    public async Task<IActionResult> Permissions(RolePermissionsViewModel model)
    {
        var role = await _roles.FindByIdAsync(model.RoleId);
        if (role is null) return NotFound();
        if (role.Name == AppRoles.Administrator)
        {
            TempData["Error"] = "The Administrator role always has every permission.";
            return RedirectToAction(nameof(Index));
        }

        var valid = await _db.Permissions.Select(p => p.Id).ToListAsync();
        var selected = model.Selected.Where(valid.Contains).Distinct().ToHashSet();
        var existing = await _db.RolePermissions.Where(rp => rp.RoleId == role.Id).ToListAsync();
        _db.RolePermissions.RemoveRange(existing.Where(rp => !selected.Contains(rp.PermissionId)));
        foreach (var pid in selected.Where(pid => existing.All(e => e.PermissionId != pid)))
            _db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = pid });
        await _db.SaveChangesAsync();
        _permissions.Invalidate();

        TempData["Success"] = $"Permissions for {role.Name} were updated.";
        return RedirectToAction(nameof(Index));
    }
}
