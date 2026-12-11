using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Security;
using PosAccounting.Infrastructure.Identity;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.UsersManage)]
public class UsersController : Controller
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly RoleManager<ApplicationRole> _roles;

    public UsersController(UserManager<ApplicationUser> users, RoleManager<ApplicationRole> roles)
    {
        _users = users;
        _roles = roles;
    }

    public async Task<IActionResult> Index(string? q)
    {
        var query = _users.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(u => u.FullName.Contains(q) || u.Email!.Contains(q));
        var list = new List<UserListItem>();
        foreach (var u in await query.OrderBy(u => u.FullName).ToListAsync())
        {
            list.Add(new UserListItem
            {
                Id = u.Id,
                FullName = u.FullName,
                Email = u.Email ?? "",
                IsActive = u.IsActive,
                IsLockedOut = u.LockoutEnd > DateTimeOffset.UtcNow,
                LastLoginAt = u.LastLoginAt,
                Roles = string.Join(", ", await _users.GetRolesAsync(u))
            });
        }
        ViewBag.Query = q;
        return View(list);
    }

    [HttpGet]
    public async Task<IActionResult> Create()
        => View("Edit", new UserEditViewModel { AvailableRoles = await RoleNamesAsync() });

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var u = await _users.FindByIdAsync(id);
        if (u is null) return NotFound();
        return View(new UserEditViewModel
        {
            Id = u.Id,
            FullName = u.FullName,
            Email = u.Email ?? "",
            PhoneNumber = u.PhoneNumber,
            IsActive = u.IsActive,
            SelectedRoles = (await _users.GetRolesAsync(u)).ToList(),
            AvailableRoles = await RoleNamesAsync()
        });
    }

    [HttpPost]
    public async Task<IActionResult> Save(UserEditViewModel model)
    {
        model.AvailableRoles = await RoleNamesAsync();
        model.SelectedRoles = model.SelectedRoles.Where(model.AvailableRoles.Contains).Distinct().ToList();
        var isNew = string.IsNullOrEmpty(model.Id);
        if (isNew && string.IsNullOrWhiteSpace(model.Password))
            ModelState.AddModelError(nameof(model.Password), "A password is required for a new user.");
        if (model.SelectedRoles.Count == 0)
            ModelState.AddModelError(nameof(model.SelectedRoles), "Choose at least one role.");
        if (!ModelState.IsValid) return View("Edit", model);

        ApplicationUser? user;
        IdentityResult result;
        if (isNew)
        {
            user = new ApplicationUser
            {
                UserName = model.Email,
                Email = model.Email,
                FullName = model.FullName,
                PhoneNumber = model.PhoneNumber,
                IsActive = model.IsActive,
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            result = await _users.CreateAsync(user, model.Password!);
        }
        else
        {
            user = await _users.FindByIdAsync(model.Id!);
            if (user is null) return NotFound();
            if (user.Id == _users.GetUserId(User) && (!model.IsActive || !model.SelectedRoles.Contains(AppRoles.Administrator))
                && await _users.IsInRoleAsync(user, AppRoles.Administrator))
            {
                ModelState.AddModelError("", "You cannot deactivate yourself or remove your own Administrator role.");
                return View("Edit", model);
            }
            user.FullName = model.FullName;
            user.Email = model.Email;
            user.UserName = model.Email;
            user.PhoneNumber = model.PhoneNumber;
            user.IsActive = model.IsActive;
            result = await _users.UpdateAsync(user);
        }

        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View("Edit", model);
        }

        var current = await _users.GetRolesAsync(user);
        await _users.RemoveFromRolesAsync(user, current.Except(model.SelectedRoles));
        await _users.AddToRolesAsync(user, model.SelectedRoles.Except(current));
        // Forces existing sessions to pick up the new roles or deactivation.
        await _users.UpdateSecurityStampAsync(user);

        TempData["Success"] = isNew ? $"User {user.FullName} was created." : $"User {user.FullName} was updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> ResetPassword(string id)
    {
        var u = await _users.FindByIdAsync(id);
        if (u is null) return NotFound();
        return View(new ResetPasswordViewModel { Id = u.Id, FullName = u.FullName });
    }

    [HttpPost]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        var u = await _users.FindByIdAsync(model.Id);
        if (u is null) return NotFound();
        model.FullName = u.FullName;
        if (!ModelState.IsValid) return View(model);
        var token = await _users.GeneratePasswordResetTokenAsync(u);
        var result = await _users.ResetPasswordAsync(u, token, model.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(model);
        }
        await _users.SetLockoutEndDateAsync(u, null);
        await _users.ResetAccessFailedCountAsync(u);
        TempData["Success"] = $"The password for {u.FullName} was reset.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Unlock(string id)
    {
        var u = await _users.FindByIdAsync(id);
        if (u is null) return NotFound();
        await _users.SetLockoutEndDateAsync(u, null);
        await _users.ResetAccessFailedCountAsync(u);
        TempData["Success"] = $"{u.FullName} was unlocked.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<List<string>> RoleNamesAsync()
        => await _roles.Roles.OrderBy(r => r.Name).Select(r => r.Name!).ToListAsync();
}
