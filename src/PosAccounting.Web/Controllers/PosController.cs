using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Operations;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.PosAccess)]
public class PosController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISalesService _sales;
    private readonly LookupService _lookups;

    public PosController(AppDbContext db, ISalesService sales, LookupService lookups)
    {
        _db = db;
        _sales = sales;
        _lookups = lookups;
    }

    public async Task<IActionResult> Index()
    {
        ViewBag.Settings = await _db.BusinessSettings.AsNoTracking().FirstAsync();
        ViewBag.Warehouses = await _lookups.WarehousesAsync();
        ViewBag.BankAccounts = await _lookups.BankAccountsAsync();
        ViewBag.WalkIn = await _db.Customers.Where(c => c.IsWalkIn).Select(c => new { c.Id, c.Name }).FirstOrDefaultAsync();
        ViewBag.Categories = await _db.Categories.Where(c => c.IsActive).OrderBy(c => c.Name).Select(c => new { c.Id, c.Name }).ToListAsync();
        return View();
    }

    /// <summary>Products for the touch grid, optionally by category.</summary>
    [HttpGet]
    public async Task<IActionResult> Grid(int? categoryId, int? warehouseId)
        => Json(await _db.Products.AsNoTracking()
            .Where(p => p.Status == ProductStatus.Active && (categoryId == null || p.CategoryId == categoryId))
            .OrderBy(p => p.Name).Take(60)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Sku,
                p.Barcode,
                p.SellingPrice,
                p.TaxRate,
                p.ImagePath,
                Unit = p.Unit!.ShortName,
                Fractions = p.Unit.AllowsFractions,
                Stock = p.Stock.Where(s => warehouseId == null || s.WarehouseId == warehouseId).Sum(s => (decimal?)s.Quantity) ?? 0
            }).ToListAsync());

    public record CheckoutLine(int ProductId, decimal Quantity, decimal Discount);
    public record CheckoutPayment(PaymentMethod Method, decimal Amount, int? AccountId, string? Reference);
    public record CheckoutRequest(List<CheckoutLine> Lines, List<CheckoutPayment> Payments, int? CustomerId, int? WarehouseId, decimal InvoiceDiscount, string? Notes);

    [HttpPost]
    public async Task<IActionResult> Checkout([FromBody] CheckoutRequest r)
    {
        if (r?.Lines is null) return BadRequest(new { error = "The cart is empty." });
        var result = await _sales.CreateSaleAsync(new CreateSaleRequest(
            r.Lines.Select(l => new SaleLineRequest(l.ProductId, l.Quantity, null, l.Discount)).ToList(),
            (r.Payments ?? new()).Select(p => new TenderRequest(p.Method, p.Amount, p.AccountId, p.Reference)).ToList(),
            r.CustomerId, r.WarehouseId, r.InvoiceDiscount, r.Notes));
        return Json(new
        {
            result.SaleId,
            result.InvoiceNumber,
            result.GrandTotal,
            result.Paid,
            result.Change,
            result.BalanceDue,
            ReceiptUrl = Url.Action("Receipt", "Sales", new { id = result.SaleId }),
            InvoiceUrl = Url.Action("Invoice", "Sales", new { id = result.SaleId })
        });
    }
}
