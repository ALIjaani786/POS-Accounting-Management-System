using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Web.Infrastructure;

/// <summary>Drop-down lists shared by several screens.</summary>
public class LookupService
{
    private readonly AppDbContext _db;
    public LookupService(AppDbContext db) => _db = db;

    public Task<List<SelectListItem>> CashAndBankAccountsAsync(int? selected = null)
        => _db.Accounts.Where(a => a.IsCashOrBank && a.IsActive && !a.IsGroup).OrderBy(a => a.Code)
            .Select(a => new SelectListItem($"{a.Code} {a.Name}", a.Id.ToString(), a.Id == selected)).ToListAsync();

    /// <summary>Bank accounts only (cash and bank accounts other than the cash drawer), for card and transfer payments.</summary>
    public Task<List<SelectListItem>> BankAccountsAsync()
        => _db.Accounts.Where(a => a.IsCashOrBank && a.IsActive && !a.IsGroup && a.SystemKey != PosAccounting.Application.Accounting.SystemAccounts.Cash)
            .OrderByDescending(a => a.SystemKey == PosAccounting.Application.Accounting.SystemAccounts.Bank).ThenBy(a => a.Code)
            .Select(a => new SelectListItem($"{a.Code} {a.Name}", a.Id.ToString())).ToListAsync();

    public Task<List<SelectListItem>> WarehousesAsync(int? selected = null)
        => _db.Warehouses.Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Name)
            .Select(w => new SelectListItem(w.Name, w.Id.ToString(), w.Id == selected)).ToListAsync();

    public Task<List<SelectListItem>> SuppliersAsync(int? selected = null)
        => _db.Suppliers.Where(s => s.IsActive).OrderBy(s => s.Name)
            .Select(s => new SelectListItem(s.Name, s.Id.ToString(), s.Id == selected)).ToListAsync();
}
