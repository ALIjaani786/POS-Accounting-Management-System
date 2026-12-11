using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Operations;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.SalesView)]
public class SalesController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISalesService _sales;
    private readonly LookupService _lookups;

    public SalesController(AppDbContext db, ISalesService sales, LookupService lookups)
    {
        _db = db;
        _sales = sales;
        _lookups = lookups;
    }

    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, string? q, SaleStatus? status, PaymentStatus? payment, int page = 1)
    {
        const int pageSize = 50;
        from ??= DateOnly.FromDateTime(DateTime.Today.AddDays(-30));
        to ??= DateOnly.FromDateTime(DateTime.Today);
        var query = _db.Sales.AsNoTracking()
            .Where(s => s.SaleDate >= from.Value.ToDateTime(TimeOnly.MinValue) && s.SaleDate < to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(s => s.InvoiceNumber.Contains(q) || s.Customer!.Name.Contains(q) || s.CashierName!.Contains(q));
        if (status is not null) query = query.Where(s => s.Status == status);
        if (payment is not null) query = query.Where(s => s.PaymentStatus == payment);

        ViewBag.Summary = await query.GroupBy(_ => 1).Select(g => new
        {
            Count = g.Count(),
            Total = g.Sum(s => s.GrandTotal),
            Tax = g.Sum(s => s.TaxAmount),
            Cost = g.Sum(s => s.CostOfGoodsSold),
            Owing = g.Sum(s => s.GrandTotal - s.PaidAmount - s.ReturnCreditAmount)
        }).FirstOrDefaultAsync();
        page = Math.Max(1, page);
        ViewBag.Total = await query.CountAsync();
        ViewBag.Page = page; ViewBag.PageSize = pageSize;
        ViewBag.From = from; ViewBag.To = to; ViewBag.Q = q; ViewBag.Status = status; ViewBag.Payment = payment;
        return View(await query.Include(s => s.Customer).OrderByDescending(s => s.SaleDate).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var sale = await LoadAsync(id);
        if (sale is null) return NotFound();
        ViewBag.Returns = await _db.SalesReturns.AsNoTracking().Include(r => r.Items).ThenInclude(i => i.Product)
            .Include(r => r.JournalEntry).Where(r => r.SaleId == id).OrderBy(r => r.ReturnDate).ToListAsync();
        ViewBag.Payments = await _db.Payments.AsNoTracking().Include(p => p.Account).Where(p => p.SaleId == id).OrderBy(p => p.PaymentDate).ToListAsync();
        return View(sale);
    }

    public async Task<IActionResult> Receipt(int id)
    {
        var sale = await LoadAsync(id);
        if (sale is null) return NotFound();
        ViewBag.Settings = await _db.BusinessSettings.AsNoTracking().FirstAsync();
        ViewBag.Payments = await _db.Payments.AsNoTracking().Where(p => p.SaleId == id && p.PaymentDate <= sale.SaleDate.AddMinutes(1)).ToListAsync();
        return View(sale);
    }

    public async Task<IActionResult> Invoice(int id)
    {
        var sale = await LoadAsync(id);
        if (sale is null) return NotFound();
        ViewBag.Settings = await _db.BusinessSettings.AsNoTracking().FirstAsync();
        return View(sale);
    }

    public async Task<IActionResult> Returns(DateOnly? from, DateOnly? to, int page = 1)
    {
        const int pageSize = 50;
        from ??= DateOnly.FromDateTime(DateTime.Today.AddDays(-30));
        to ??= DateOnly.FromDateTime(DateTime.Today);
        var q = _db.SalesReturns.AsNoTracking().Where(r => r.ReturnDate >= from.Value.ToDateTime(TimeOnly.MinValue) && r.ReturnDate < to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
        page = Math.Max(1, page);
        ViewBag.Total = await q.CountAsync();
        ViewBag.Page = page; ViewBag.PageSize = pageSize; ViewBag.From = from; ViewBag.To = to;
        return View(await q.Include(r => r.Sale).Include(r => r.Customer).OrderByDescending(r => r.ReturnDate).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync());
    }

    [HasPermission(Permissions.SalesReturn), HttpGet]
    public async Task<IActionResult> Return(int id)
    {
        var sale = await LoadAsync(id);
        if (sale is null) return NotFound();
        if (sale.Items.All(i => i.ReturnedQuantity >= i.Quantity))
        {
            TempData["Error"] = "Everything on this invoice has already been returned.";
            return RedirectToAction(nameof(Details), new { id });
        }
        ViewBag.Accounts = await _lookups.CashAndBankAccountsAsync();
        return View(sale);
    }

    [HasPermission(Permissions.SalesReturn), HttpPost]
    public async Task<IActionResult> Return(int id, List<int> itemId, List<decimal> qty, List<int> restock, string? reason, int? refundAccountId)
    {
        var lines = itemId.Select((sid, i) => new ReturnLineRequest(sid, i < qty.Count ? qty[i] : 0, restock.Contains(sid)))
            .Where(l => l.Quantity > 0).ToList();
        var result = await _sales.CreateReturnAsync(new SalesReturnRequest(id, lines, reason, refundAccountId));
        TempData["Success"] = $"Return {result.ReturnNumber} for {result.Total:N2} was recorded."
            + (result.Refunded > 0 ? $" Refund {result.Refunded:N2} to the customer." : "")
            + (result.Credited > 0 ? $" {result.Credited:N2} was taken off the customer's balance." : "");
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<PosAccounting.Domain.Entities.Sale?> LoadAsync(int id)
        => _db.Sales.AsNoTracking().Include(s => s.Customer).Include(s => s.Warehouse).Include(s => s.JournalEntry)
            .Include(s => s.Items).ThenInclude(i => i.Product).ThenInclude(p => p!.Unit)
            .FirstOrDefaultAsync(s => s.Id == id);
}
