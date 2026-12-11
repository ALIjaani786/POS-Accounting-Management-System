using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Operations;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.PurchasesView)]
public class PurchasesController : Controller
{
    private readonly AppDbContext _db;
    private readonly IPurchaseService _purchases;
    private readonly LookupService _lookups;

    public PurchasesController(AppDbContext db, IPurchaseService purchases, LookupService lookups)
    {
        _db = db;
        _purchases = purchases;
        _lookups = lookups;
    }

    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, string? q, PurchaseStatus? status, PaymentStatus? payment, int page = 1)
    {
        const int pageSize = 50;
        from ??= DateOnly.FromDateTime(DateTime.Today.AddDays(-90));
        to ??= DateOnly.FromDateTime(DateTime.Today);
        var query = _db.Purchases.AsNoTracking().Where(p => p.OrderDate >= from && p.OrderDate <= to);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(p => p.PurchaseNumber.Contains(q) || p.Supplier!.Name.Contains(q) || p.SupplierInvoiceNumber!.Contains(q));
        if (status is not null) query = query.Where(p => p.Status == status);
        if (payment is not null) query = query.Where(p => p.PaymentStatus == payment && p.Status == PurchaseStatus.Received);
        ViewBag.Summary = await query.Where(p => p.Status == PurchaseStatus.Received).GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Total = g.Sum(p => p.GrandTotal), Owing = g.Sum(p => p.GrandTotal - p.PaidAmount - p.ReturnCreditAmount) })
            .FirstOrDefaultAsync();
        ViewBag.Open = await query.CountAsync(p => p.Status == PurchaseStatus.Ordered);
        page = Math.Max(1, page);
        ViewBag.Total = await query.CountAsync();
        ViewBag.Page = page; ViewBag.PageSize = pageSize;
        ViewBag.From = from; ViewBag.To = to; ViewBag.Q = q;
        return View(await query.Include(p => p.Supplier).OrderByDescending(p => p.OrderDate).ThenByDescending(p => p.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var p = await LoadAsync(id);
        if (p is null) return NotFound();
        ViewBag.Returns = await _db.PurchaseReturns.AsNoTracking().Include(r => r.Items).ThenInclude(i => i.Product).Include(r => r.JournalEntry)
            .Where(r => r.PurchaseId == id).ToListAsync();
        ViewBag.Payments = await _db.Payments.AsNoTracking().Include(x => x.Account).Where(x => x.PurchaseId == id).ToListAsync();
        return View(p);
    }

    public async Task<IActionResult> Print(int id)
    {
        var p = await LoadAsync(id);
        if (p is null) return NotFound();
        ViewBag.Settings = await _db.BusinessSettings.AsNoTracking().FirstAsync();
        return View(p);
    }

    [HasPermission(Permissions.PurchasesManage), HttpGet]
    public async Task<IActionResult> Create(int? supplierId)
    {
        ViewBag.Suppliers = await _lookups.SuppliersAsync(supplierId);
        ViewBag.Warehouses = await _lookups.WarehousesAsync();
        ViewBag.Accounts = await _lookups.CashAndBankAccountsAsync();
        ViewBag.DefaultTax = await _db.BusinessSettings.Select(s => s.DefaultTaxRate).FirstAsync();
        return View();
    }

    public record PurchaseForm(int SupplierId, int? WarehouseId, DateOnly OrderDate, DateOnly? DueDate, string? SupplierInvoiceNumber,
        decimal InvoiceDiscount, decimal ShippingCost, string? Notes, bool ReceiveNow, decimal PayNow, int? PaymentAccountId, List<PurchaseLineRequest> Lines);

    [HasPermission(Permissions.PurchasesManage), HttpPost]
    public async Task<IActionResult> Create([FromBody] PurchaseForm f)
    {
        var id = await _purchases.CreateAsync(new CreatePurchaseRequest(f.SupplierId, f.Lines ?? new(), f.OrderDate, f.WarehouseId,
            f.SupplierInvoiceNumber, f.InvoiceDiscount, f.ShippingCost, f.DueDate, f.Notes, f.ReceiveNow, f.PayNow, f.PaymentAccountId));
        TempData["Success"] = f.ReceiveNow ? "The purchase was received into stock." : "The purchase order was saved.";
        return Json(new { url = Url.Action(nameof(Details), new { id }) });
    }

    [HasPermission(Permissions.PurchasesManage), HttpPost]
    public async Task<IActionResult> Receive(int id, DateOnly? date)
    {
        await _purchases.ReceiveAsync(id, date ?? DateOnly.FromDateTime(DateTime.Today));
        TempData["Success"] = "The goods were received into stock and the supplier's account was updated.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HasPermission(Permissions.PurchasesManage), HttpPost]
    public async Task<IActionResult> Cancel(int id)
    {
        await _purchases.CancelAsync(id);
        TempData["Success"] = "The purchase order was cancelled.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HasPermission(Permissions.PurchasesManage), HttpGet]
    public async Task<IActionResult> Return(int id)
    {
        var p = await LoadAsync(id);
        if (p is null) return NotFound();
        ViewBag.Accounts = await _lookups.CashAndBankAccountsAsync();
        return View(p);
    }

    [HasPermission(Permissions.PurchasesManage), HttpPost]
    public async Task<IActionResult> Return(int id, List<int> itemId, List<decimal> qty, string? reason, int? refundAccountId)
    {
        var lines = itemId.Select((pid, i) => new PurchaseReturnLineRequest(pid, i < qty.Count ? qty[i] : 0)).Where(l => l.Quantity > 0).ToList();
        var r = await _purchases.CreateReturnAsync(new PurchaseReturnRequest(id, lines, reason, refundAccountId));
        TempData["Success"] = $"Return {r.ReturnNumber} for {r.Total:N2} was recorded."
            + (r.Credited > 0 ? $" {r.Credited:N2} was taken off what we owe." : "")
            + (r.Refunded > 0 ? $" {r.Refunded:N2} refund is due from the supplier." : "");
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<PosAccounting.Domain.Entities.Purchase?> LoadAsync(int id)
        => _db.Purchases.AsNoTracking().Include(p => p.Supplier).Include(p => p.Warehouse).Include(p => p.JournalEntry)
            .Include(p => p.Items).ThenInclude(i => i.Product).FirstOrDefaultAsync(p => p.Id == id);
}
