using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Operations;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.ProductsView)]
public class ProductsController : Controller
{
    private static readonly string[] ImageTypes = { ".jpg", ".jpeg", ".png", ".webp" };
    private const long MaxImageBytes = 2 * 1024 * 1024;

    private readonly AppDbContext _db;
    private readonly IStockAdjustmentService _adjustments;
    private readonly IWebHostEnvironment _env;

    public ProductsController(AppDbContext db, IStockAdjustmentService adjustments, IWebHostEnvironment env)
    {
        _db = db;
        _adjustments = adjustments;
        _env = env;
    }

    public async Task<IActionResult> Index(string? q, int? categoryId, ProductStatus? status, bool lowStock = false, int page = 1)
    {
        const int pageSize = 50;
        var query = _db.Products.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(p => p.Name.Contains(q) || p.Sku.Contains(q) || p.Barcode == q);
        if (categoryId is not null) query = query.Where(p => p.CategoryId == categoryId);
        if (status is not null) query = query.Where(p => p.Status == status);

        var rows = query.Select(p => new ProductListItem
        {
            Id = p.Id,
            Name = p.Name,
            Sku = p.Sku,
            Barcode = p.Barcode,
            Category = p.Category!.Name,
            Brand = p.Brand!.Name,
            Unit = p.Unit!.ShortName,
            SellingPrice = p.SellingPrice,
            AverageCost = p.AverageCost,
            Quantity = p.Stock.Sum(s => (decimal?)s.Quantity) ?? 0,
            MinimumStockLevel = p.MinimumStockLevel,
            Status = p.Status,
            ImagePath = p.ImagePath
        });
        if (lowStock) rows = rows.Where(p => p.Quantity <= p.MinimumStockLevel);

        page = Math.Max(1, page);
        ViewBag.Total = await rows.CountAsync();
        ViewBag.Page = page;
        ViewBag.PageSize = pageSize;
        ViewBag.Q = q; ViewBag.CategoryId = categoryId; ViewBag.Status = status; ViewBag.LowStock = lowStock;
        ViewBag.Categories = await _db.Categories.OrderBy(c => c.Name).Select(c => new SelectListItem(c.Name, c.Id.ToString())).ToListAsync();
        return View(await rows.OrderBy(p => p.Name).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var p = await _db.Products.AsNoTracking().Include(x => x.Category).Include(x => x.Brand).Include(x => x.Unit)
            .Include(x => x.Stock).ThenInclude(s => s.Warehouse).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        ViewBag.Movements = await _db.StockMovements.AsNoTracking().Include(m => m.Warehouse)
            .Where(m => m.ProductId == id).OrderByDescending(m => m.Id).Take(50).ToListAsync();
        return View(p);
    }

    [HasPermission(Permissions.ProductsManage), HttpGet]
    public async Task<IActionResult> Create()
    {
        var m = new ProductEditViewModel { Sku = await NextSkuAsync() };
        await FillListsAsync(m);
        return View("Edit", m);
    }

    [HasPermission(Permissions.ProductsManage), HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await _db.Products.FindAsync(id);
        if (p is null) return NotFound();
        var m = new ProductEditViewModel
        {
            Id = p.Id,
            Name = p.Name,
            Sku = p.Sku,
            Barcode = p.Barcode,
            CategoryId = p.CategoryId,
            BrandId = p.BrandId,
            UnitId = p.UnitId,
            PurchasePrice = p.PurchasePrice,
            SellingPrice = p.SellingPrice,
            TaxRate = p.TaxRate,
            MinimumStockLevel = p.MinimumStockLevel,
            Status = p.Status,
            Description = p.Description,
            ImagePath = p.ImagePath,
            AverageCost = p.AverageCost
        };
        await FillListsAsync(m);
        return View(m);
    }

    [HasPermission(Permissions.ProductsManage), HttpPost]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> Save(ProductEditViewModel m)
    {
        var isNew = m.Id is null;
        var p = isNew ? new Product() : await _db.Products.FindAsync(m.Id);
        if (p is null) return NotFound();

        m.Sku = m.Sku.Trim();
        m.Barcode = string.IsNullOrWhiteSpace(m.Barcode) ? null : m.Barcode.Trim();
        if (await _db.Products.AnyAsync(x => x.Sku == m.Sku && x.Id != p.Id))
            ModelState.AddModelError(nameof(m.Sku), "Another product already uses this SKU.");
        if (m.Barcode is not null && await _db.Products.AnyAsync(x => x.Barcode == m.Barcode && x.Id != p.Id))
            ModelState.AddModelError(nameof(m.Barcode), "Another product already uses this barcode.");
        if (m.Image is not null)
        {
            var ext = Path.GetExtension(m.Image.FileName).ToLowerInvariant();
            if (!ImageTypes.Contains(ext)) ModelState.AddModelError(nameof(m.Image), "Use a JPG, PNG or WebP image.");
            if (m.Image.Length > MaxImageBytes) ModelState.AddModelError(nameof(m.Image), "The image must be 2 MB or smaller.");
        }
        if (isNew && m.OpeningQuantity > 0 && m.OpeningUnitCost is null && m.PurchasePrice <= 0)
            ModelState.AddModelError(nameof(m.OpeningUnitCost), "Enter a unit cost for the opening stock.");
        if (!ModelState.IsValid)
        {
            m.ImagePath = p.ImagePath;
            await FillListsAsync(m);
            return View("Edit", m);
        }

        p.Name = m.Name.Trim(); p.Sku = m.Sku; p.Barcode = m.Barcode;
        p.CategoryId = m.CategoryId!.Value; p.BrandId = m.BrandId; p.UnitId = m.UnitId!.Value;
        p.PurchasePrice = m.PurchasePrice; p.SellingPrice = m.SellingPrice; p.TaxRate = m.TaxRate;
        p.MinimumStockLevel = m.MinimumStockLevel; p.Status = m.Status; p.Description = m.Description;

        if (m.RemoveImage || m.Image is not null) DeleteImage(p.ImagePath);
        if (m.RemoveImage) p.ImagePath = null;
        if (m.Image is not null) p.ImagePath = await SaveImageAsync(m.Image);

        if (isNew) _db.Products.Add(p);
        await _db.SaveChangesAsync();

        if (isNew && m.OpeningQuantity > 0)
        {
            var warehouse = await _db.Warehouses.Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).Select(w => w.Id).FirstAsync();
            await _adjustments.CreateAsync(new StockAdjustmentRequest(DateOnly.FromDateTime(DateTime.Today), StockMovementType.OpeningStock,
                warehouse, new[] { new AdjustmentLine(p.Id, m.OpeningQuantity, m.OpeningUnitCost ?? m.PurchasePrice) }, $"Opening stock for {p.Name}"));
        }

        TempData["Success"] = $"{p.Name} was saved.";
        return RedirectToAction(nameof(Details), new { id = p.Id });
    }

    [HasPermission(Permissions.ProductsManage), HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var p = await _db.Products.FindAsync(id);
        if (p is null) return NotFound();
        var used = await _db.StockMovements.AnyAsync(m => m.ProductId == id) || await _db.SaleItems.AnyAsync(i => i.ProductId == id)
                   || await _db.PurchaseItems.AnyAsync(i => i.ProductId == id);
        if (used)
        {
            p.Status = ProductStatus.Inactive;
            TempData["Success"] = $"{p.Name} has history, so it was set to inactive instead of being deleted.";
        }
        else
        {
            _db.Inventory.RemoveRange(_db.Inventory.Where(i => i.ProductId == id));
            _db.Products.Remove(p);
            DeleteImage(p.ImagePath);
            TempData["Success"] = $"{p.Name} was deleted.";
        }
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Product search used by the POS, purchases and stock screens.</summary>
    [HttpGet]
    [HasPermission(Permissions.ProductsView)]
    public async Task<IActionResult> Search(string? q, bool activeOnly = true, int? warehouseId = null)
    {
        var query = _db.Products.AsNoTracking();
        if (activeOnly) query = query.Where(p => p.Status == ProductStatus.Active);
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(p => p.Barcode == q || p.Sku == q || p.Name.Contains(q) || p.Sku.Contains(q));
        }
        var list = await query.OrderBy(p => p.Barcode == q || p.Sku == q ? 0 : 1).ThenBy(p => p.Name).Take(20)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Sku,
                p.Barcode,
                p.SellingPrice,
                p.PurchasePrice,
                p.AverageCost,
                p.TaxRate,
                p.ImagePath,
                Unit = p.Unit!.ShortName,
                Fractions = p.Unit.AllowsFractions,
                Stock = p.Stock.Where(s => warehouseId == null || s.WarehouseId == warehouseId).Sum(s => (decimal?)s.Quantity) ?? 0
            }).ToListAsync();
        return Json(list);
    }

    private async Task<string> SaveImageAsync(IFormFile file)
    {
        var dir = Path.Combine(_env.WebRootPath, "uploads", "products");
        Directory.CreateDirectory(dir);
        var name = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
        await using var fs = System.IO.File.Create(Path.Combine(dir, name));
        await file.CopyToAsync(fs);
        return $"/uploads/products/{name}";
    }

    private void DeleteImage(string? path)
    {
        if (string.IsNullOrEmpty(path) || !path.StartsWith("/uploads/products/")) return;
        var full = Path.Combine(_env.WebRootPath, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (System.IO.File.Exists(full)) System.IO.File.Delete(full);
    }

    private async Task<string> NextSkuAsync()
    {
        var n = await _db.Products.CountAsync() + 1;
        string sku;
        do sku = $"P{n++:00000}"; while (await _db.Products.AnyAsync(p => p.Sku == sku));
        return sku;
    }

    private async Task FillListsAsync(ProductEditViewModel m)
    {
        m.Categories = await _db.Categories.Where(c => c.IsActive || c.Id == m.CategoryId).OrderBy(c => c.Name).Select(c => new SelectListItem(c.Name, c.Id.ToString())).ToListAsync();
        m.Brands = await _db.Brands.Where(b => b.IsActive || b.Id == m.BrandId).OrderBy(b => b.Name).Select(b => new SelectListItem(b.Name, b.Id.ToString())).ToListAsync();
        m.Units = await _db.Units.OrderBy(u => u.Name).Select(u => new SelectListItem($"{u.Name} ({u.ShortName})", u.Id.ToString())).ToListAsync();
    }
}
