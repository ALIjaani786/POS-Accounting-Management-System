using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Operations;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.InventoryView)]
public class InventoryController : Controller
{
    private readonly AppDbContext _db;
    private readonly IStockAdjustmentService _adjustments;

    public InventoryController(AppDbContext db, IStockAdjustmentService adjustments)
    {
        _db = db;
        _adjustments = adjustments;
    }

    /// <summary>Stock levels and valuation per product and warehouse.</summary>
    public async Task<IActionResult> Index(int? warehouseId, string? q, bool lowStock = false)
    {
        var rows = _db.Products.AsNoTracking().Where(p => p.Status == ProductStatus.Active || p.Stock.Any(s => s.Quantity != 0))
            .Select(p => new StockRow
            {
                ProductId = p.Id,
                Name = p.Name,
                Sku = p.Sku,
                Category = p.Category!.Name,
                Unit = p.Unit!.ShortName,
                Quantity = p.Stock.Where(s => warehouseId == null || s.WarehouseId == warehouseId).Sum(s => (decimal?)s.Quantity) ?? 0,
                AverageCost = p.AverageCost,
                MinimumStockLevel = p.MinimumStockLevel,
                SellingPrice = p.SellingPrice
            });
        if (!string.IsNullOrWhiteSpace(q)) rows = rows.Where(r => r.Name.Contains(q) || r.Sku.Contains(q));
        if (lowStock) rows = rows.Where(r => r.Quantity <= r.MinimumStockLevel);
        var list = await rows.OrderBy(r => r.Name).ToListAsync();
        ViewBag.Warehouses = await WarehouseListAsync(warehouseId);
        ViewBag.WarehouseId = warehouseId; ViewBag.Q = q; ViewBag.LowStock = lowStock;
        return View(list);
    }

    public async Task<IActionResult> Movements(int? productId, int? warehouseId, StockMovementType? type, DateOnly? from, DateOnly? to, int page = 1)
    {
        const int pageSize = 100;
        var q = _db.StockMovements.AsNoTracking();
        if (productId is not null) q = q.Where(m => m.ProductId == productId);
        if (warehouseId is not null) q = q.Where(m => m.WarehouseId == warehouseId);
        if (type is not null) q = q.Where(m => m.Type == type);
        if (from is not null) q = q.Where(m => m.MovementDate >= from.Value.ToDateTime(TimeOnly.MinValue));
        if (to is not null) q = q.Where(m => m.MovementDate < to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
        page = Math.Max(1, page);
        ViewBag.Total = await q.CountAsync();
        ViewBag.Page = page; ViewBag.PageSize = pageSize;
        ViewBag.Warehouses = await WarehouseListAsync(warehouseId);
        ViewBag.Product = productId is null ? null : await _db.Products.Where(p => p.Id == productId).Select(p => p.Name).FirstOrDefaultAsync();
        ViewBag.Filter = new { productId, warehouseId, type, from, to };
        var list = await q.Include(m => m.Product).Include(m => m.Warehouse).OrderByDescending(m => m.MovementDate).ThenByDescending(m => m.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return View(list);
    }

    public async Task<IActionResult> Adjustments(int page = 1)
    {
        const int pageSize = 50;
        page = Math.Max(1, page);
        ViewBag.Total = await _db.StockAdjustments.CountAsync();
        ViewBag.Page = page; ViewBag.PageSize = pageSize;
        return View(await _db.StockAdjustments.AsNoTracking().Include(a => a.Warehouse).Include(a => a.ToWarehouse).Include(a => a.JournalEntry)
            .OrderByDescending(a => a.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    public async Task<IActionResult> Adjustment(int id)
    {
        var a = await _db.StockAdjustments.AsNoTracking().Include(x => x.Warehouse).Include(x => x.ToWarehouse).Include(x => x.JournalEntry)
            .Include(x => x.Items).ThenInclude(i => i.Product).FirstOrDefaultAsync(x => x.Id == id);
        return a is null ? NotFound() : View(a);
    }

    [HasPermission(Permissions.InventoryManage), HttpGet]
    public async Task<IActionResult> NewAdjustment(StockMovementType type = StockMovementType.AdjustmentIn)
    {
        ViewBag.Type = type;
        ViewBag.Warehouses = await WarehouseListAsync(null, activeOnly: true);
        return View();
    }

    public record AdjustmentForm(DateOnly Date, StockMovementType Type, int WarehouseId, int? ToWarehouseId, string? Reason, List<AdjustmentLine> Lines);

    [HasPermission(Permissions.InventoryManage), HttpPost]
    public async Task<IActionResult> NewAdjustment([FromBody] AdjustmentForm f)
    {
        var id = await _adjustments.CreateAsync(new StockAdjustmentRequest(f.Date, f.Type, f.WarehouseId, f.Lines ?? new(), f.Reason, f.ToWarehouseId));
        TempData["Success"] = "The stock adjustment was posted.";
        return Json(new { url = Url.Action(nameof(Adjustment), new { id }) });
    }

    private async Task<List<SelectListItem>> WarehouseListAsync(int? selected, bool activeOnly = false)
        => await _db.Warehouses.Where(w => !activeOnly || w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Name)
            .Select(w => new SelectListItem(w.Name, w.Id.ToString(), w.Id == selected)).ToListAsync();

    public class StockRow
    {
        public int ProductId { get; set; }
        public string Name { get; set; } = "";
        public string Sku { get; set; } = "";
        public string Category { get; set; } = "";
        public string Unit { get; set; } = "";
        public decimal Quantity { get; set; }
        public decimal AverageCost { get; set; }
        public decimal MinimumStockLevel { get; set; }
        public decimal SellingPrice { get; set; }
        public decimal Value => Math.Round(Quantity * AverageCost, 2);
    }
}
