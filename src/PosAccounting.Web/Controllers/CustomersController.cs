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

[HasPermission(Permissions.CustomersView)]
public class CustomersController : Controller
{
    private readonly AppDbContext _db;
    private readonly IPartyBalanceService _balances;
    private readonly ISalesService _sales;
    private readonly IDocumentNumberService _numbers;
    private readonly LookupService _lookups;

    public CustomersController(AppDbContext db, IPartyBalanceService balances, ISalesService sales, IDocumentNumberService numbers, LookupService lookups)
    {
        _db = db;
        _balances = balances;
        _sales = sales;
        _numbers = numbers;
        _lookups = lookups;
    }

    public async Task<IActionResult> Index(string? q, bool owing = false)
    {
        var query = _db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(c => c.Name.Contains(q) || c.Code.Contains(q) || c.Phone!.Contains(q));
        var balances = await _balances.CustomerBalancesAsync();
        var list = (await query.OrderBy(c => c.Name).ToListAsync()).Select(c => new PartyListItem
        {
            Id = c.Id,
            Code = c.Code,
            Name = c.Name,
            Phone = c.Phone,
            City = c.City,
            CreditLimit = c.CreditLimit,
            Balance = balances.GetValueOrDefault(c.Id),
            IsActive = c.IsActive,
            IsWalkIn = c.IsWalkIn
        }).Where(c => !owing || c.Balance != 0).ToList();
        ViewBag.Q = q; ViewBag.Owing = owing;
        ViewBag.ControlTotal = balances.Values.Sum();
        return View(list);
    }

    public async Task<IActionResult> Details(int id)
    {
        var c = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        ViewBag.Balance = await _balances.CustomerBalanceAsync(id);
        ViewBag.Statement = await _balances.CustomerStatementAsync(id);
        ViewBag.Sales = await _db.Sales.AsNoTracking().Where(s => s.CustomerId == id).OrderByDescending(s => s.SaleDate).Take(50).ToListAsync();
        ViewBag.Payments = await _db.Payments.AsNoTracking().Include(p => p.Account).Where(p => p.CustomerId == id).OrderByDescending(p => p.PaymentDate).Take(50).ToListAsync();
        return View(c);
    }

    [HasPermission(Permissions.CustomersManage), HttpGet]
    public IActionResult Create() => View("Edit", new PartyEditViewModel());

    [HasPermission(Permissions.CustomersManage), HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await _db.Customers.FindAsync(id);
        if (c is null) return NotFound();
        return View(new PartyEditViewModel
        {
            Id = c.Id,
            Code = c.Code,
            Name = c.Name,
            Phone = c.Phone,
            Email = c.Email,
            Address = c.Address,
            City = c.City,
            TaxNumber = c.TaxNumber,
            CreditLimit = c.CreditLimit,
            Notes = c.Notes,
            IsActive = c.IsActive
        });
    }

    [HasPermission(Permissions.CustomersManage), HttpPost]
    public async Task<IActionResult> Save(PartyEditViewModel m)
    {
        var c = m.Id is int id ? await _db.Customers.FindAsync(id) : new Customer();
        if (c is null) return NotFound();
        if (!string.IsNullOrWhiteSpace(m.Code) && await _db.Customers.AnyAsync(x => x.Code == m.Code && x.Id != c.Id))
            ModelState.AddModelError(nameof(m.Code), "Another customer already uses this code.");
        if (!m.IsActive && c.Id != 0 && await _balances.CustomerBalanceAsync(c.Id) != 0)
            ModelState.AddModelError(nameof(m.IsActive), "Customers with an outstanding balance cannot be deactivated.");
        if (!ModelState.IsValid) return View("Edit", m);

        c.Code = string.IsNullOrWhiteSpace(m.Code) ? (c.Code is { Length: > 0 } ? c.Code : await _numbers.NextAsync(DocumentKeys.Customer)) : m.Code.Trim();
        c.Name = m.Name.Trim(); c.Phone = m.Phone; c.Email = m.Email; c.Address = m.Address; c.City = m.City;
        c.TaxNumber = m.TaxNumber; c.CreditLimit = m.CreditLimit; c.Notes = m.Notes; c.IsActive = m.IsActive;
        if (m.Id is null) _db.Customers.Add(c);
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Customer {c.Name} was saved.";
        return RedirectToAction(nameof(Details), new { id = c.Id });
    }

    [HasPermission(Permissions.CustomersManage), HttpGet]
    public async Task<IActionResult> ReceivePayment(int id, int? saleId)
    {
        var c = await _db.Customers.FindAsync(id);
        if (c is null) return NotFound();
        var m = new PaymentFormViewModel { PartyId = id, PartyName = c.Name, Outstanding = await _balances.CustomerBalanceAsync(id), DocumentId = saleId };
        m.Amount = m.Outstanding;
        await FillAsync(m);
        return View(m);
    }

    [HasPermission(Permissions.CustomersManage), HttpPost]
    public async Task<IActionResult> ReceivePayment(PaymentFormViewModel m)
    {
        if (!ModelState.IsValid)
        {
            await FillAsync(m);
            return View(m);
        }
        await _sales.ReceivePaymentAsync(new CustomerPaymentRequest(m.PartyId, m.Amount, m.Method,
            m.Method == PaymentMethod.Cash && m.AccountId is null ? null : m.AccountId, m.DocumentId, m.Reference, m.Date, m.Notes));
        TempData["Success"] = $"Payment of {m.Amount:N2} was recorded.";
        return RedirectToAction(nameof(Details), new { id = m.PartyId });
    }

    /// <summary>Customer search for the POS.</summary>
    [HttpGet]
    public async Task<IActionResult> Search(string? q)
    {
        var query = _db.Customers.AsNoTracking().Where(c => c.IsActive);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(c => c.Name.Contains(q) || c.Phone!.Contains(q) || c.Code == q);
        var list = await query.OrderByDescending(c => c.IsWalkIn).ThenBy(c => c.Name).Take(15)
            .Select(c => new { c.Id, c.Name, c.Phone, c.Code, c.CreditLimit, c.IsWalkIn }).ToListAsync();
        var balances = await _balances.CustomerBalancesAsync();
        return Json(list.Select(c => new { c.Id, c.Name, c.Phone, c.Code, c.CreditLimit, c.IsWalkIn, Balance = balances.GetValueOrDefault(c.Id) }));
    }

    private async Task FillAsync(PaymentFormViewModel m)
    {
        m.Accounts = await _lookups.CashAndBankAccountsAsync(m.AccountId);
        m.Documents = await _db.Sales.Where(s => s.CustomerId == m.PartyId && s.GrandTotal - s.PaidAmount - s.ReturnCreditAmount > 0)
            .OrderBy(s => s.SaleDate)
            .Select(s => new SelectListItem($"{s.InvoiceNumber} ({s.SaleDate:dd MMM yyyy}) owing {s.GrandTotal - s.PaidAmount - s.ReturnCreditAmount:N2}", s.Id.ToString(), s.Id == m.DocumentId))
            .ToListAsync();
    }
}
