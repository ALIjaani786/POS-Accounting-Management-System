using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Expenses;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.ExpensesView)]
public class ExpensesController : Controller
{
    private static readonly string[] AllowedFiles = { ".pdf", ".jpg", ".jpeg", ".png", ".webp" };
    private readonly AppDbContext _db;
    private readonly IExpenseService _expenses;
    private readonly LookupService _lookups;
    private readonly IWebHostEnvironment _env;

    public ExpensesController(AppDbContext db, IExpenseService expenses, LookupService lookups, IWebHostEnvironment env)
    {
        _db = db;
        _expenses = expenses;
        _lookups = lookups;
        _env = env;
    }

    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, int? categoryId, ExpenseStatus? status, string? q, int page = 1)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.Today);
        var start = from ?? new DateOnly(end.Year, end.Month, 1);
        var query = _db.Expenses.AsNoTracking().Include(e => e.ExpenseCategory).Include(e => e.PaymentAccount)
            .Where(e => e.ExpenseDate >= start && e.ExpenseDate <= end);
        if (categoryId is not null) query = query.Where(e => e.ExpenseCategoryId == categoryId);
        if (status is not null) query = query.Where(e => e.Status == status);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(e => e.ExpenseNumber.Contains(q) || e.Description.Contains(q) || e.Reference!.Contains(q));
        const int size = 50;
        ViewBag.Total = await query.CountAsync();
        ViewBag.Page = Math.Max(1, page); ViewBag.PageSize = size;
        ViewBag.ByCategory = await query.Where(e => e.Status == ExpenseStatus.Posted)
            .GroupBy(e => e.ExpenseCategory!.Name).Select(g => new { Name = g.Key, Amount = g.Sum(x => x.Amount) })
            .OrderByDescending(x => x.Amount).ToListAsync();
        ViewBag.PostedTotal = await query.Where(e => e.Status == ExpenseStatus.Posted).SumAsync(e => (decimal?)e.Amount) ?? 0m;
        ViewBag.DraftTotal = await query.Where(e => e.Status == ExpenseStatus.Draft).SumAsync(e => (decimal?)e.Amount) ?? 0m;
        ViewBag.From = start; ViewBag.To = end; ViewBag.Q = q; ViewBag.CategoryId = categoryId; ViewBag.Status = status;
        ViewBag.Categories = new SelectList(await _db.ExpenseCategories.OrderBy(c => c.Name).ToListAsync(), "Id", "Name", categoryId);
        var list = await query.OrderByDescending(e => e.ExpenseDate).ThenByDescending(e => e.Id).Skip((Math.Max(1, page) - 1) * size).Take(size).ToListAsync();
        return View(list);
    }

    public async Task<IActionResult> Details(int id)
    {
        var e = await _db.Expenses.AsNoTracking().Include(x => x.ExpenseCategory).ThenInclude(c => c!.Account)
            .Include(x => x.PaymentAccount).Include(x => x.JournalEntry).FirstOrDefaultAsync(x => x.Id == id);
        return e is null ? NotFound() : View(e);
    }

    [HasPermission(Permissions.ExpensesManage)]
    public async Task<IActionResult> Create()
    {
        await LoadAsync();
        return View("Edit", new ExpenseForm());
    }

    [HasPermission(Permissions.ExpensesManage)]
    public async Task<IActionResult> Edit(int id)
    {
        var e = await _db.Expenses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (e is null) return NotFound();
        if (e.Status != ExpenseStatus.Draft)
        {
            TempData["Error"] = $"{e.ExpenseNumber} is {e.Status} and can no longer be edited. Cancel it and record it again.";
            return RedirectToAction(nameof(Details), new { id });
        }
        await LoadAsync();
        return View(new ExpenseForm
        {
            Id = e.Id,
            ExpenseDate = e.ExpenseDate,
            ExpenseCategoryId = e.ExpenseCategoryId,
            Description = e.Description,
            Amount = e.Amount,
            PaymentAccountId = e.PaymentAccountId,
            Reference = e.Reference,
            AttachmentPath = e.AttachmentPath,
            PostNow = false
        });
    }

    [HasPermission(Permissions.ExpensesManage), HttpPost]
    public async Task<IActionResult> Save(ExpenseForm f)
    {
        if (!ModelState.IsValid)
        {
            await LoadAsync();
            return View("Edit", f);
        }
        string? path = null;
        if (f.Attachment is { Length: > 0 })
        {
            var ext = Path.GetExtension(f.Attachment.FileName).ToLowerInvariant();
            if (!AllowedFiles.Contains(ext) || f.Attachment.Length > 5 * 1024 * 1024)
                throw new BusinessRuleException("Attach a PDF or an image (JPG, PNG, WEBP) of up to 5 MB.");
            var dir = Path.Combine(_env.WebRootPath, "uploads", "expenses");
            Directory.CreateDirectory(dir);
            var name = $"{Guid.NewGuid():N}{ext}";
            await using (var fs = System.IO.File.Create(Path.Combine(dir, name))) await f.Attachment.CopyToAsync(fs);
            path = "/uploads/expenses/" + name;
        }
        var req = new ExpenseRequest(f.ExpenseDate, f.ExpenseCategoryId, f.Description, f.Amount, f.PaymentAccountId, f.Reference, path);
        int id;
        if (f.Id is int existing)
        {
            await _expenses.UpdateAsync(existing, req);
            if (f.PostNow) await _expenses.PostAsync(existing);
            id = existing;
        }
        else id = await _expenses.CreateAsync(req, f.PostNow);
        TempData["Success"] = f.PostNow ? "Expense recorded and posted to the ledger." : "Expense saved as a draft.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HasPermission(Permissions.ExpensesManage), HttpPost]
    public async Task<IActionResult> Post(int id)
    {
        await _expenses.PostAsync(id);
        TempData["Success"] = "Expense posted to the ledger.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HasPermission(Permissions.ExpensesManage), HttpPost]
    public async Task<IActionResult> Cancel(int id, string reason)
    {
        await _expenses.CancelAsync(id, reason);
        TempData["Success"] = "Expense cancelled. If it was posted, a reversal entry has been made.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // ------------------------------------------------------------------ Categories

    [HasPermission(Permissions.ExpensesManage)]
    public async Task<IActionResult> Categories()
    {
        ViewBag.Accounts = new SelectList(await _db.Accounts.Where(a => a.Type == AccountType.Expense && !a.IsGroup && a.IsActive)
            .OrderBy(a => a.Code).Select(a => new { a.Id, Name = a.Code + " · " + a.Name }).ToListAsync(), "Id", "Name");
        return View(await _db.ExpenseCategories.AsNoTracking().Include(c => c.Account).OrderBy(c => c.Name).ToListAsync());
    }

    [HasPermission(Permissions.ExpensesManage), HttpPost]
    public async Task<IActionResult> SaveCategory(int? id, string name, int accountId)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessRuleException("Enter a category name.");
        var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.Id == accountId && a.Type == AccountType.Expense && !a.IsGroup)
                  ?? throw new BusinessRuleException("Choose an expense account for the category.");
        name = name.Trim();
        if (await _db.ExpenseCategories.AnyAsync(c => c.Name == name && c.Id != id)) throw new BusinessRuleException($"A category named {name} already exists.");
        var cat = id is int x ? await _db.ExpenseCategories.FindAsync(x) ?? throw new BusinessRuleException("Category not found.") : new ExpenseCategory();
        cat.Name = name;
        cat.AccountId = acc.Id;
        if (id is null) _db.ExpenseCategories.Add(cat);
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Category {name} saved.";
        return RedirectToAction(nameof(Categories));
    }

    [HasPermission(Permissions.ExpensesManage), HttpPost]
    public async Task<IActionResult> ToggleCategory(int id)
    {
        var cat = await _db.ExpenseCategories.FindAsync(id) ?? throw new BusinessRuleException("Category not found.");
        cat.IsActive = !cat.IsActive;
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Categories));
    }

    private async Task LoadAsync()
    {
        ViewBag.Categories = new SelectList(await _db.ExpenseCategories.Where(c => c.IsActive).OrderBy(c => c.Name).ToListAsync(), "Id", "Name");
        ViewBag.PayFrom = await _lookups.CashAndBankAccountsAsync();
    }
}
