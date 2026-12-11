using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

[HasPermission(Permissions.AccountsView)]
public class ChartOfAccountsController : Controller
{
    private readonly AppDbContext _db;
    public ChartOfAccountsController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Index(bool showInactive = false)
    {
        var accounts = await _db.Accounts.AsNoTracking().OrderBy(a => a.Code).ToListAsync();

        // Balances straight from posted ledger lines.
        var sums = await _db.JournalEntryLines
            .Where(l => l.JournalEntry!.Status == JournalStatus.Posted || l.JournalEntry.Status == JournalStatus.Reversed)
            .GroupBy(l => l.AccountId)
            .Select(g => new { g.Key, Net = g.Sum(x => x.Debit - x.Credit) })
            .ToDictionaryAsync(x => x.Key, x => x.Net);

        var children = accounts.ToLookup(a => a.ParentId);
        decimal NetOf(Account a) => (sums.TryGetValue(a.Id, out var n) ? n : 0) + children[a.Id].Sum(NetOf);

        var rows = new List<AccountTreeRow>();
        void Walk(int? parentId, int depth)
        {
            foreach (var a in children[parentId].OrderBy(a => a.Code))
            {
                if (!showInactive && !a.IsActive) continue;
                var net = NetOf(a);
                rows.Add(new AccountTreeRow
                {
                    Id = a.Id,
                    Code = a.Code,
                    Name = a.Name,
                    Type = a.Type,
                    SubType = a.SubType,
                    ParentId = a.ParentId,
                    Depth = depth,
                    IsGroup = a.IsGroup,
                    IsSystem = a.IsSystem,
                    IsActive = a.IsActive,
                    IsCashOrBank = a.IsCashOrBank,
                    SystemKey = a.SystemKey,
                    Balance = a.IsDebitNormal ? net : -net
                });
                Walk(a.Id, depth + 1);
            }
        }
        Walk(null, 0);
        ViewBag.ShowInactive = showInactive;
        return View(rows);
    }

    [HasPermission(Permissions.AccountsManage), HttpGet]
    public async Task<IActionResult> Create(int? parentId)
    {
        var model = new AccountEditViewModel { ParentId = parentId };
        if (parentId is int pid && await _db.Accounts.FindAsync(pid) is { } parent)
        {
            model.Type = parent.Type;
            model.SubType = parent.SubType;
            model.CashFlowCategory = parent.CashFlowCategory;
            model.Code = await SuggestCodeAsync(parent);
        }
        await FillOptionsAsync(model);
        return View("Edit", model);
    }

    [HasPermission(Permissions.AccountsManage), HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var a = await _db.Accounts.FindAsync(id);
        if (a is null) return NotFound();
        var model = new AccountEditViewModel
        {
            Id = a.Id,
            Code = a.Code,
            Name = a.Name,
            ParentId = a.ParentId,
            Type = a.Type,
            SubType = a.SubType,
            CashFlowCategory = a.CashFlowCategory,
            IsGroup = a.IsGroup,
            IsCashOrBank = a.IsCashOrBank,
            IsActive = a.IsActive,
            Description = a.Description,
            IsSystem = a.IsSystem,
            HasPostings = await _db.JournalEntryLines.AnyAsync(l => l.AccountId == id)
        };
        await FillOptionsAsync(model);
        return View(model);
    }

    [HasPermission(Permissions.AccountsManage), HttpPost]
    public async Task<IActionResult> Save(AccountEditViewModel model)
    {
        var isNew = model.Id is null;
        var entity = isNew ? new Account() : await _db.Accounts.FindAsync(model.Id);
        if (entity is null) return NotFound();
        model.IsSystem = entity.IsSystem;
        model.HasPostings = !isNew && await _db.JournalEntryLines.AnyAsync(l => l.AccountId == entity.Id);

        Account? parent = model.ParentId is int pid ? await _db.Accounts.FindAsync(pid) : null;
        if (model.ParentId is not null && parent is null) ModelState.AddModelError(nameof(model.ParentId), "Parent account not found.");
        if (parent is not null)
        {
            if (!parent.IsGroup) ModelState.AddModelError(nameof(model.ParentId), "The parent must be a group account.");
            if (parent.Type != model.Type) ModelState.AddModelError(nameof(model.ParentId), $"The parent is a {parent.Type} account, so this account must be one too.");
            if (!isNew && await IsDescendantAsync(parent.Id, entity.Id)) ModelState.AddModelError(nameof(model.ParentId), "An account cannot be placed under itself.");
        }
        if (parent is null && !(isNew == false && entity.ParentId is null))
            ModelState.AddModelError(nameof(model.ParentId), "Choose a parent account. Only the five main classes are top-level.");
        if (await _db.Accounts.AnyAsync(a => a.Code == model.Code && a.Id != entity.Id))
            ModelState.AddModelError(nameof(model.Code), "Another account already uses this code.");
        if (model.IsGroup && model.IsCashOrBank)
            ModelState.AddModelError(nameof(model.IsCashOrBank), "A group account cannot be a cash or bank account.");
        if (model.IsCashOrBank && model.Type != AccountType.Asset)
            ModelState.AddModelError(nameof(model.IsCashOrBank), "Cash and bank accounts must be assets.");

        if (!isNew)
        {
            if (entity.IsSystem && (entity.Type != model.Type || entity.IsGroup != model.IsGroup || entity.SubType != model.SubType))
                ModelState.AddModelError("", "This is a system account used by automatic postings. Its type and classification are fixed.");
            if (entity.IsSystem && !model.IsActive)
                ModelState.AddModelError(nameof(model.IsActive), "System accounts cannot be deactivated.");
            if (model.HasPostings && (entity.Type != model.Type || (!entity.IsGroup && model.IsGroup)))
                ModelState.AddModelError("", "This account already has postings, so its type cannot change and it cannot become a group.");
            if (entity.IsGroup && !model.IsGroup && await _db.Accounts.AnyAsync(a => a.ParentId == entity.Id))
                ModelState.AddModelError(nameof(model.IsGroup), "This group has sub-accounts, so it must stay a group.");
            if (!model.IsActive && entity.IsActive && await BalanceAsync(entity.Id) != 0)
                ModelState.AddModelError(nameof(model.IsActive), "Only accounts with a zero balance can be deactivated.");
        }

        if (!ModelState.IsValid)
        {
            await FillOptionsAsync(model);
            return View("Edit", model);
        }

        entity.Code = model.Code.Trim();
        entity.Name = model.Name.Trim();
        if (parent is not null) entity.ParentId = parent.Id;
        entity.Type = model.Type;
        entity.SubType = model.SubType;
        entity.CashFlowCategory = model.IsCashOrBank ? CashFlowCategory.None : model.CashFlowCategory;
        entity.IsGroup = model.IsGroup;
        entity.IsCashOrBank = model.IsCashOrBank;
        entity.IsActive = model.IsActive;
        entity.Description = model.Description;
        if (isNew) _db.Accounts.Add(entity);
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Account {entity.Code} {entity.Name} was saved.";
        return RedirectToAction(nameof(Index));
    }

    [HasPermission(Permissions.AccountsManage), HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var a = await _db.Accounts.FindAsync(id);
        if (a is null) return NotFound();
        string? reason = a.IsSystem ? "it is a system account"
            : await _db.Accounts.AnyAsync(x => x.ParentId == id) ? "it has sub-accounts"
            : await _db.JournalEntryLines.AnyAsync(l => l.AccountId == id) ? "it has journal postings (deactivate it instead)"
            : await _db.ExpenseCategories.AnyAsync(c => c.AccountId == id) ? "an expense category uses it"
            : null;
        if (reason is not null)
        {
            TempData["Error"] = $"{a.Code} {a.Name} cannot be deleted because {reason}.";
            return RedirectToAction(nameof(Index));
        }
        _db.Accounts.Remove(a);
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Account {a.Code} {a.Name} was deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<decimal> BalanceAsync(int accountId)
        => await _db.JournalEntryLines
            .Where(l => l.AccountId == accountId && (l.JournalEntry!.Status == JournalStatus.Posted || l.JournalEntry.Status == JournalStatus.Reversed))
            .SumAsync(l => (decimal?)(l.Debit - l.Credit)) ?? 0;

    private async Task<bool> IsDescendantAsync(int candidateId, int accountId)
    {
        var parents = await _db.Accounts.Select(a => new { a.Id, a.ParentId }).ToDictionaryAsync(a => a.Id, a => a.ParentId);
        int? cur = candidateId;
        while (cur is int c)
        {
            if (c == accountId) return true;
            cur = parents.GetValueOrDefault(c);
        }
        return false;
    }

    private async Task<string> SuggestCodeAsync(Account parent)
    {
        var siblingCodes = await _db.Accounts.Where(a => a.ParentId == parent.Id).Select(a => a.Code).ToListAsync();
        if (!int.TryParse(parent.Code, out var baseCode)) return parent.Code + "-1";
        var step = parent.ParentId is null ? 100 : 10;
        var max = siblingCodes.Select(c => int.TryParse(c, out var n) ? n : 0).DefaultIfEmpty(baseCode).Max();
        var next = max + step;
        while (await _db.Accounts.AnyAsync(a => a.Code == next.ToString())) next++;
        return next.ToString();
    }

    private async Task FillOptionsAsync(AccountEditViewModel model)
    {
        model.ParentOptions = (await _db.Accounts.Where(a => a.IsGroup && a.IsActive && a.Id != model.Id)
                .OrderBy(a => a.Code).Select(a => new { a.Id, a.Code, a.Name, a.Type }).ToListAsync())
            .Select(a => (a.Id, $"{a.Code} {a.Name}", a.Type)).ToList();
    }
}
