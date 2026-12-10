using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Entities;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

/// <summary>Categories, brands, units and warehouses: the small lists products depend on.</summary>
[HasPermission(Permissions.ProductsView)]
public class CategoriesController : Controller
{
    private readonly AppDbContext _db;
    public CategoriesController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(string tab = "categories")
    {
        ViewBag.Tab = tab;
        ViewBag.Categories = await _db.Categories.AsNoTracking().Include(c => c.Parent).OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name, c.Description, Parent = c.Parent!.Name, c.ParentId, c.IsActive, Products = _db.Products.Count(p => p.CategoryId == c.Id) })
            .ToListAsync();
        ViewBag.Brands = await _db.Brands.AsNoTracking().OrderBy(b => b.Name)
            .Select(b => new { b.Id, b.Name, b.IsActive, Products = _db.Products.Count(p => p.BrandId == b.Id) }).ToListAsync();
        ViewBag.Units = await _db.Units.AsNoTracking().OrderBy(u => u.Name)
            .Select(u => new { u.Id, u.Name, u.ShortName, u.AllowsFractions, Products = _db.Products.Count(p => p.UnitId == u.Id) }).ToListAsync();
        ViewBag.Warehouses = await _db.Warehouses.AsNoTracking().OrderBy(w => w.Code)
            .Select(w => new { w.Id, w.Code, w.Name, w.Address, w.IsDefault, w.IsActive, Value = _db.Inventory.Where(i => i.WarehouseId == w.Id).Sum(i => (decimal?)(i.Quantity * i.Product!.AverageCost)) ?? 0 })
            .ToListAsync();
        return View();
    }

    [HasPermission(Permissions.ProductsManage), HttpPost]
    public async Task<IActionResult> SaveCategory(SimpleItemViewModel m)
    {
        var name = m.Name.Trim();
        if (await _db.Categories.AnyAsync(c => c.Name == name && c.Id != m.Id)) return Fail("categories", $"A category called {name} already exists.");
        var c = m.Id is int id ? await _db.Categories.FindAsync(id) : new Category();
        if (c is null) return NotFound();
        if (m.ParentId == c.Id && c.Id != 0) return Fail("categories", "A category cannot be its own parent.");
        c.Name = name; c.Description = m.Extra; c.ParentId = m.ParentId; c.IsActive = m.IsActive;
        if (m.Id is null) _db.Categories.Add(c);
        await _db.SaveChangesAsync();
        return Done("categories", $"Category {name} was saved.");
    }

    [HasPermission(Permissions.ProductsManage), HttpPost]
    public async Task<IActionResult> DeleteCategory(int id)
    {
        var c = await _db.Categories.FindAsync(id);
        if (c is null) return NotFound();
        if (await _db.Products.AnyAsync(p => p.CategoryId == id) || await _db.Categories.AnyAsync(x => x.ParentId == id))
            return Fail("categories", $"{c.Name} still has products or sub-categories.");
        _db.Categories.Remove(c);
        await _db.SaveChangesAsync();
        return Done("categories", $"Category {c.Name} was deleted.");
    }

    [HasPermission(Permissions.ProductsManage), HttpPost]
    public async Task<IActionResult> SaveBrand(SimpleItemViewModel m)
    {
        var name = m.Name.Trim();
        if (await _db.Brands.AnyAsync(b => b.Name == name && b.Id != m.Id)) return Fail("brands", $"A brand called {name} already exists.");
        var b = m.Id is int id ? await _db.Brands.FindAsync(id) : new Brand();
        if (b is null) return NotFound();
        b.Name = name; b.IsActive = m.IsActive;
        if (m.Id is null) _db.Brands.Add(b);
        await _db.SaveChangesAsync();
        return Done("brands", $"Brand {name} was saved.");
    }

    [HasPermission(Permissions.ProductsManage), HttpPost]
    public async Task<IActionResult> DeleteBrand(int id)
    {
        var b = await _db.Brands.FindAsync(id);
        if (b is null) return NotFound();
        if (await _db.Products.AnyAsync(p => p.BrandId == id)) return Fail("brands", $"{b.Name} is used by products.");
        _db.Brands.Remove(b);
        await _db.SaveChangesAsync();
        return Done("brands", $"Brand {b.Name} was deleted.");
    }

    [HasPermission(Permissions.ProductsManage), HttpPost]
    public async Task<IActionResult> SaveUnit(SimpleItemViewModel m)
    {
        var name = m.Name.Trim();
        if (string.IsNullOrWhiteSpace(m.Code)) return Fail("units", "Enter a short name, such as pc or kg.");
        if (await _db.Units.AnyAsync(u => u.Name == name && u.Id != m.Id)) return Fail("units", $"A unit called {name} already exists.");
        var u = m.Id is int id ? await _db.Units.FindAsync(id) : new Unit();
        if (u is null) return NotFound();
        u.Name = name; u.ShortName = m.Code.Trim(); u.AllowsFractions = m.Flag;
        if (m.Id is null) _db.Units.Add(u);
        await _db.SaveChangesAsync();
        return Done("units", $"Unit {name} was saved.");
    }

    [HasPermission(Permissions.InventoryManage), HttpPost]
    public async Task<IActionResult> SaveWarehouse(SimpleItemViewModel m)
    {
        var code = (m.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) return Fail("warehouses", "Enter a warehouse code.");
        if (await _db.Warehouses.AnyAsync(w => w.Code == code && w.Id != m.Id)) return Fail("warehouses", $"Code {code} is already used.");
        var w = m.Id is int id ? await _db.Warehouses.FindAsync(id) : new Warehouse();
        if (w is null) return NotFound();
        if (!m.IsActive && w.Id != 0 && await _db.Inventory.AnyAsync(i => i.WarehouseId == w.Id && i.Quantity != 0))
            return Fail("warehouses", $"{w.Name} still holds stock. Transfer it out before deactivating.");
        w.Code = code; w.Name = m.Name.Trim(); w.Address = m.Extra; w.IsActive = m.IsActive;
        if (m.Flag)
        {
            await _db.Warehouses.Where(x => x.IsDefault).ForEachAsync(x => x.IsDefault = false);
            w.IsDefault = true;
            w.IsActive = true;
        }
        if (m.Id is null) _db.Warehouses.Add(w);
        await _db.SaveChangesAsync();
        return Done("warehouses", $"Warehouse {w.Name} was saved.");
    }

    private IActionResult Fail(string tab, string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Index), new { tab });
    }

    private IActionResult Done(string tab, string message)
    {
        TempData["Success"] = message;
        return RedirectToAction(nameof(Index), new { tab });
    }
}
