using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Common;
using PosAccounting.Application.Operations;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.SuppliersView)]
public class SuppliersController : Controller
{
    private readonly AppDbContext _db;
    private readonly IPartyBalanceService _balances;
    private readonly IPurchaseService _purchases;
    private readonly IDocumentNumberService _numbers;
    private readonly LookupService _lookups;

    public SuppliersController(AppDbContext db, IPartyBalanceService balances, IPurchaseService purchases, IDocumentNumberService numbers, LookupService lookups)
    {
        _db = db;
        _balances = balances;
        _purchases = purchases;
        _numbers = numbers;
        _lookups = lookups;
    }

    public async Task<IActionResult> Index(string? q, bool owing = false)
    {
        var query = _db.Suppliers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(s => s.Name.Contains(q) || s.Code.Contains(q) || s.Phone!.Contains(q));
        var balances = await _balances.SupplierBalancesAsync();
        var list = (await query.OrderBy(s => s.Name).ToListAsync()).Select(s => new PartyListItem
        {
            Id = s.Id,
            Code = s.Code,
            Name = s.Name,
            Phone = s.Phone,
            City = s.City,
            Balance = balances.GetValueOrDefault(s.Id),
            IsActive = s.IsActive
        }).Where(s => !owing || s.Balance != 0).ToList();
        ViewBag.Q = q; ViewBag.Owing = owing;
        ViewBag.ControlTotal = balances.Values.Sum();
        return View(list);
    }

    public async Task<IActionResult> Details(int id)
    {
        var s = await _db.Suppliers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (s is null) return NotFound();
        ViewBag.Balance = await _balances.SupplierBalanceAsync(id);
        ViewBag.Statement = await _balances.SupplierStatementAsync(id);
        ViewBag.Purchases = await _db.Purchases.AsNoTracking().Where(p => p.SupplierId == id).OrderByDescending(p => p.OrderDate).Take(50).ToListAsync();
        ViewBag.Payments = await _db.Payments.AsNoTracking().Include(p => p.Account).Where(p => p.SupplierId == id).OrderByDescending(p => p.PaymentDate).Take(50).ToListAsync();
        return View(s);
    }

    [HasPermission(Permissions.SuppliersManage), HttpGet]
    public IActionResult Create() => View("Edit", new PartyEditViewModel());

    [HasPermission(Permissions.SuppliersManage), HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var s = await _db.Suppliers.FindAsync(id);
        if (s is null) return NotFound();
        return View(new PartyEditViewModel
        {
            Id = s.Id,
            Code = s.Code,
            Name = s.Name,
            ContactPerson = s.ContactPerson,
            Phone = s.Phone,
            Email = s.Email,
            Address = s.Address,
            City = s.City,
            TaxNumber = s.TaxNumber,
            PaymentTermsDays = s.PaymentTermsDays,
            Notes = s.Notes,
            IsActive = s.IsActive
        });
    }

    [HasPermission(Permissions.SuppliersManage), HttpPost]
    public async Task<IActionResult> Save(PartyEditViewModel m)
    {
        var s = m.Id is int id ? await _db.Suppliers.FindAsync(id) : new Supplier();
        if (s is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(m.Code) && await _db.Suppliers.AnyAsync(x => x.Code == m.Code && x.Id != s.Id))
            ModelState.AddModelError(nameof(m.Code), "Another supplier already uses this code.");
        if (!m.IsActive && s.Id != 0 && await _balances.SupplierBalanceAsync(s.Id) != 0)
            ModelState.AddModelError(nameof(m.IsActive), "Suppliers with an outstanding balance cannot be deactivated.");
        if (!ModelState.IsValid) return View("Edit", m);

        s.Code = string.IsNullOrWhiteSpace(m.Code) ? (s.Code is { Length: > 0 } ? s.Code : await _numbers.NextAsync(DocumentKeys.Supplier)) : m.Code.Trim();
        s.Name = m.Name.Trim(); s.ContactPerson = m.ContactPerson; s.Phone = m.Phone; s.Email = m.Email; s.Address = m.Address;
        s.City = m.City; s.TaxNumber = m.TaxNumber; s.PaymentTermsDays = m.PaymentTermsDays; s.Notes = m.Notes; s.IsActive = m.IsActive;
        if (m.Id is null) _db.Suppliers.Add(s);
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Supplier {s.Name} was saved.";
        return RedirectToAction(nameof(Details), new { id = s.Id });
    }

    [HasPermission(Permissions.PurchasesManage), HttpGet]
    public async Task<IActionResult> Pay(int id, int? purchaseId)
    {
        var s = await _db.Suppliers.FindAsync(id);
        if (s is null) return NotFound();
        var m = new PaymentFormViewModel { PartyId = id, PartyName = s.Name, Outstanding = await _balances.SupplierBalanceAsync(id), DocumentId = purchaseId };
        m.Amount = m.Outstanding;
        await FillAsync(m);
        return View(m);
    }

    [HasPermission(Permissions.PurchasesManage), HttpPost]
    public async Task<IActionResult> Pay(PaymentFormViewModel m)
    {
        if (!ModelState.IsValid)
        {
            await FillAsync(m);
            return View(m);
        }
        await _purchases.PaySupplierAsync(new SupplierPaymentRequest(m.PartyId, m.Amount, m.Method,
            m.Method == PaymentMethod.Cash && m.AccountId is null ? null : m.AccountId, m.DocumentId, m.Reference, m.Date, m.Notes));
        TempData["Success"] = $"Payment of {m.Amount:N2} was recorded.";
        return RedirectToAction(nameof(Details), new { id = m.PartyId });
    }

    private async Task FillAsync(PaymentFormViewModel m)
    {
        m.Accounts = await _lookups.CashAndBankAccountsAsync(m.AccountId);
        m.Documents = await _db.Purchases.Where(p => p.SupplierId == m.PartyId && p.Status == PurchaseStatus.Received && p.GrandTotal - p.PaidAmount - p.ReturnCreditAmount > 0)
            .OrderBy(p => p.OrderDate)
            .Select(p => new SelectListItem($"{p.PurchaseNumber} ({p.OrderDate:dd MMM yyyy}) owing {p.GrandTotal - p.PaidAmount - p.ReturnCreditAmount:N2}", p.Id.ToString(), p.Id == m.DocumentId))
            .ToListAsync();
    }
}
