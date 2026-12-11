using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Security;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;
using PosAccounting.Web.Infrastructure;
using PosAccounting.Web.Models;

namespace PosAccounting.Web.Controllers;

/// <summary>
/// The journal register and manual journal entries: draft, submit, approve and post, reject, reverse.
/// Posted entries can never be edited or deleted; a mistake is corrected with a reversal.
/// </summary>
[HasPermission(Permissions.AccountsView)]
public class JournalsController : Controller
{
    private readonly AppDbContext _db;
    private readonly IJournalPostingService _journals;
    private readonly IPermissionService _perms;

    public JournalsController(AppDbContext db, IJournalPostingService journals, IPermissionService perms)
    {
        _db = db;
        _journals = journals;
        _perms = perms;
    }

    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, string? q, JournalStatus? status, JournalSourceType? source, int page = 1)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.Today);
        var start = from ?? end.AddMonths(-1);
        var query = _db.JournalEntries.AsNoTracking().Where(j => j.EntryDate >= start && j.EntryDate <= end);
        if (status is not null) query = query.Where(j => j.Status == status);
        if (source is not null) query = query.Where(j => j.SourceType == source);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(j => j.EntryNumber.Contains(q) || j.Description.Contains(q) || j.Reference!.Contains(q));
        const int size = 50;
        ViewBag.Total = await query.CountAsync();
        ViewBag.Page = Math.Max(1, page); ViewBag.PageSize = size;
        var list = await query.OrderByDescending(j => j.EntryDate).ThenByDescending(j => j.Id)
            .Skip((Math.Max(1, page) - 1) * size).Take(size)
            .Select(j => new JournalListItem(j.Id, j.EntryNumber, j.EntryDate, j.Description, j.Reference, j.SourceType, j.Status,
                j.Lines.Sum(l => l.Debit), j.CreatedBy))
            .ToListAsync();
        ViewBag.From = start; ViewBag.To = end; ViewBag.Q = q; ViewBag.Status = status; ViewBag.Source = source;
        ViewBag.PendingCount = await _db.JournalEntries.CountAsync(j => j.Status == JournalStatus.PendingApproval);
        return View(list);
    }

    public async Task<IActionResult> Details(int id)
    {
        var j = await _db.JournalEntries.AsNoTracking()
            .Include(x => x.Lines.OrderBy(l => l.LineOrder)).ThenInclude(l => l.Account)
            .Include(x => x.Lines).ThenInclude(l => l.Customer)
            .Include(x => x.Lines).ThenInclude(l => l.Supplier)
            .Include(x => x.Lines).ThenInclude(l => l.Employee)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (j is null) return NotFound();
        ViewBag.SourceLink = SourceLink(j.SourceType, j.SourceId);
        ViewBag.ReversalOf = j.ReversalOfId is int r ? await _db.JournalEntries.Where(x => x.Id == r).Select(x => x.EntryNumber).FirstOrDefaultAsync() : null;
        ViewBag.ReversedBy = j.ReversedById is int b ? await _db.JournalEntries.Where(x => x.Id == b).Select(x => x.EntryNumber).FirstOrDefaultAsync() : null;
        ViewBag.CanCreate = await _perms.HasAsync(User, Permissions.JournalsCreate);
        ViewBag.CanApprove = await _perms.HasAsync(User, Permissions.JournalsApprove);
        ViewBag.RequireApproval = await _db.BusinessSettings.Select(s => s.RequireJournalApproval).FirstOrDefaultAsync();
        return View(j);
    }

    private string? SourceLink(JournalSourceType type, int? id) => id is null ? null : type switch
    {
        JournalSourceType.Sale => Url.Action("Details", "Sales", new { id }),
        JournalSourceType.Purchase => Url.Action("Details", "Purchases", new { id }),
        JournalSourceType.Expense => Url.Action("Details", "Expenses", new { id }),
        JournalSourceType.Payroll or JournalSourceType.PayrollPayment => Url.Action("Details", "Payroll", new { id }),
        JournalSourceType.StockAdjustment => Url.Action("Adjustment", "Inventory", new { id }),
        JournalSourceType.Reversal => Url.Action("Details", "Journals", new { id }),
        _ => null
    };

    [HasPermission(Permissions.JournalsCreate)]
    public async Task<IActionResult> Create()
    {
        await LoadLookupsAsync();
        return View("Edit", new JournalForm { EntryDate = DateOnly.FromDateTime(DateTime.Today) });
    }

    [HasPermission(Permissions.JournalsCreate)]
    public async Task<IActionResult> Edit(int id)
    {
        var j = await _db.JournalEntries.AsNoTracking().Include(x => x.Lines.OrderBy(l => l.LineOrder)).FirstOrDefaultAsync(x => x.Id == id);
        if (j is null) return NotFound();
        if (j.Status is not (JournalStatus.Draft or JournalStatus.Rejected))
        {
            TempData["Error"] = $"{j.EntryNumber} is {j.Status} and can no longer be edited.";
            return RedirectToAction(nameof(Details), new { id });
        }
        await LoadLookupsAsync();
        return View(new JournalForm
        {
            Id = j.Id,
            EntryNumber = j.EntryNumber,
            EntryDate = j.EntryDate,
            Description = j.Description,
            Reference = j.Reference is not null && j.Reference.StartsWith("Rejected:") ? null : j.Reference,
            Lines = j.Lines.Select(l => new JournalFormLine(l.AccountId, l.Debit, l.Credit, l.Description, l.CustomerId, l.SupplierId, l.EmployeeId)).ToList()
        });
    }

    private async Task LoadLookupsAsync()
    {
        ViewBag.Accounts = await _db.Accounts.AsNoTracking().Where(a => !a.IsGroup && a.IsActive && a.SubType != AccountSubType.CurrentYearProfit)
            .OrderBy(a => a.Code).Select(a => new { a.Id, a.Code, a.Name, a.SystemKey }).ToListAsync();
        ViewBag.Customers = await _db.Customers.AsNoTracking().Where(c => c.IsActive && !c.IsWalkIn).OrderBy(c => c.Name).Select(c => new { c.Id, c.Name }).ToListAsync();
        ViewBag.Suppliers = await _db.Suppliers.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name).Select(c => new { c.Id, c.Name }).ToListAsync();
        ViewBag.Employees = await _db.Employees.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.FullName).Select(c => new { c.Id, Name = c.FullName }).ToListAsync();
    }

    /// <summary>Saves a draft. action = "draft", "submit" (for approval) or "post" (when approval is not required).</summary>
    [HasPermission(Permissions.JournalsCreate), HttpPost]
    public async Task<IActionResult> Save([FromBody] JournalForm f)
    {
        var lines = (f.Lines ?? new()).Where(l => l.Debit != 0 || l.Credit != 0).ToList();
        await CheckPartyTagsAsync(lines);
        var req = new JournalEntryRequest(f.EntryDate, f.Description ?? "", lines
            .Select(l => new JournalLineRequest(l.AccountId, l.Debit, l.Credit, string.IsNullOrWhiteSpace(l.Description) ? null : l.Description,
                l.CustomerId, l.SupplierId, l.EmployeeId)).ToList(), JournalSourceType.Manual, null, string.IsNullOrWhiteSpace(f.Reference) ? null : f.Reference.Trim());
        var entry = f.Id is int id ? await _journals.UpdateDraftAsync(id, req) : await _journals.CreateDraftAsync(req);

        if (f.Action == "submit") await _journals.SubmitForApprovalAsync(entry.Id);
        else if (f.Action == "post")
        {
            var requireApproval = await _db.BusinessSettings.Select(s => s.RequireJournalApproval).FirstOrDefaultAsync();
            if (requireApproval && !await _perms.HasAsync(User, Permissions.JournalsApprove))
                throw new BusinessRuleException("Manual journals need approval. Submit the entry for approval instead.");
            await _journals.ApproveAndPostAsync(entry.Id);
        }
        return Json(new { url = Url.Action(nameof(Details), new { id = entry.Id }) });
    }

    /// <summary>Receivable lines must name a customer and payable lines a supplier, so the customer and supplier balances stay right.</summary>
    private async Task CheckPartyTagsAsync(List<JournalFormLine> lines)
    {
        var ids = lines.Select(l => l.AccountId).Distinct().ToList();
        var keys = await _db.Accounts.Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, a.SystemKey, a.Name }).ToListAsync();
        foreach (var l in lines)
        {
            var a = keys.FirstOrDefault(k => k.Id == l.AccountId);
            if (a?.SystemKey == SystemAccounts.AccountsReceivable && l.CustomerId is null)
                throw new BusinessRuleException($"Choose the customer for the {a.Name} line.");
            if (a?.SystemKey == SystemAccounts.AccountsPayable && l.SupplierId is null)
                throw new BusinessRuleException($"Choose the supplier for the {a.Name} line.");
            if (a?.SystemKey == SystemAccounts.SalariesPayable && l.EmployeeId is null)
                throw new BusinessRuleException($"Choose the employee for the {a.Name} line.");
        }
    }

    [HasPermission(Permissions.JournalsCreate), HttpPost]
    public async Task<IActionResult> Submit(int id)
    {
        await _journals.SubmitForApprovalAsync(id);
        TempData["Success"] = "Submitted for approval.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HasPermission(Permissions.JournalsApprove), HttpPost]
    public async Task<IActionResult> Approve(int id)
    {
        var e = await _journals.ApproveAndPostAsync(id);
        TempData["Success"] = $"{e.EntryNumber} approved and posted to the ledger.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HasPermission(Permissions.JournalsApprove), HttpPost]
    public async Task<IActionResult> Reject(int id, string reason)
    {
        await _journals.RejectAsync(id, string.IsNullOrWhiteSpace(reason) ? "No reason given" : reason.Trim());
        TempData["Success"] = "Entry rejected and returned for correction.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HasPermission(Permissions.JournalsApprove), HttpPost]
    public async Task<IActionResult> Reverse(int id, DateOnly? date, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessRuleException("Give a reason for the reversal.");
        var r = await _journals.ReverseAsync(id, date ?? DateOnly.FromDateTime(DateTime.Today), reason.Trim());
        TempData["Success"] = $"Reversed by {r.EntryNumber}.";
        return RedirectToAction(nameof(Details), new { id = r.Id });
    }

    [HasPermission(Permissions.JournalsCreate), HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var j = await _db.JournalEntries.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
        if (j is null) return NotFound();
        if (j.Status is not (JournalStatus.Draft or JournalStatus.Rejected) || j.SourceType != JournalSourceType.Manual)
            throw new BusinessRuleException("Only manual draft or rejected entries can be deleted. Posted entries are reversed instead.");
        _db.JournalEntries.Remove(j);
        await _db.SaveChangesAsync();
        TempData["Success"] = $"Draft {j.EntryNumber} deleted.";
        return RedirectToAction(nameof(Index));
    }
}
