using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Common;
using PosAccounting.Application.Expenses;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

public class ExpenseService : IExpenseService
{
    private readonly AppDbContext _db;
    private readonly IJournalPostingService _journals;
    private readonly IDocumentNumberService _numbers;

    public ExpenseService(AppDbContext db, IJournalPostingService journals, IDocumentNumberService numbers)
    {
        _db = db;
        _journals = journals;
        _numbers = numbers;
    }

    private async Task ValidateAsync(ExpenseRequest r, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(r.Description)) throw new BusinessRuleException("Enter a description for the expense.");
        if (MoneyMath.R2(r.Amount) <= 0) throw new BusinessRuleException("The expense amount must be more than zero.");
        var cat = await _db.ExpenseCategories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == r.ExpenseCategoryId, ct)
                  ?? throw new BusinessRuleException("Choose an expense category.");
        if (!cat.IsActive) throw new BusinessRuleException($"The category {cat.Name} is inactive.");
        var paidFrom = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == r.PaymentAccountId, ct)
                       ?? throw new BusinessRuleException("Choose the cash or bank account the expense was paid from.");
        if (!paidFrom.IsCashOrBank || paidFrom.IsGroup || !paidFrom.IsActive)
            throw new BusinessRuleException($"{paidFrom.Name} is not an active cash or bank account.");
    }

    public async Task<int> CreateAsync(ExpenseRequest request, bool post, CancellationToken ct = default)
    {
        await ValidateAsync(request, ct);
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var e = new Expense { ExpenseNumber = await _numbers.NextAsync(DocumentKeys.Expense, ct) };
        Apply(e, request);
        _db.Expenses.Add(e);
        await _db.SaveChangesAsync(ct);
        if (post) await PostInternalAsync(e, ct);
        await tx.CommitAsync(ct);
        return e.Id;
    }

    public async Task UpdateAsync(int expenseId, ExpenseRequest request, CancellationToken ct = default)
    {
        var e = await LoadAsync(expenseId, ct);
        if (e.Status != ExpenseStatus.Draft) throw new BusinessRuleException($"{e.ExpenseNumber} is {e.Status} and can no longer be edited.");
        await ValidateAsync(request, ct);
        Apply(e, request);
        await _db.SaveChangesAsync(ct);
    }

    public async Task PostAsync(int expenseId, CancellationToken ct = default)
    {
        var e = await LoadAsync(expenseId, ct);
        if (e.Status != ExpenseStatus.Draft) throw new BusinessRuleException($"{e.ExpenseNumber} is already {e.Status}.");
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        await PostInternalAsync(e, ct);
        await tx.CommitAsync(ct);
    }

    public async Task CancelAsync(int expenseId, string reason, CancellationToken ct = default)
    {
        var e = await LoadAsync(expenseId, ct);
        if (e.Status == ExpenseStatus.Cancelled) throw new BusinessRuleException($"{e.ExpenseNumber} is already cancelled.");
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessRuleException("Give a reason for cancelling the expense.");
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        if (e.Status == ExpenseStatus.Posted && e.JournalEntryId is int jid)
            await _journals.ReverseAsync(jid, DateOnly.FromDateTime(DateTime.Today) < e.ExpenseDate ? e.ExpenseDate : DateOnly.FromDateTime(DateTime.Today), reason, ct);
        e.Status = ExpenseStatus.Cancelled;
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task PostInternalAsync(Expense e, CancellationToken ct)
    {
        var cat = await _db.ExpenseCategories.AsNoTracking().FirstAsync(c => c.Id == e.ExpenseCategoryId, ct);
        var amount = MoneyMath.R2(e.Amount);
        var entry = await _journals.PostAsync(new JournalEntryRequest(e.ExpenseDate, $"Expense {e.ExpenseNumber}: {e.Description}", new[]
        {
            new JournalLineRequest(cat.AccountId, amount, 0, e.Description),
            new JournalLineRequest(e.PaymentAccountId, 0, amount, e.Description),
        }, JournalSourceType.Expense, e.Id, e.Reference ?? e.ExpenseNumber), ct);
        e.JournalEntryId = entry.Id;
        e.Status = ExpenseStatus.Posted;
        await _db.SaveChangesAsync(ct);
    }

    private static void Apply(Expense e, ExpenseRequest r)
    {
        e.ExpenseDate = r.ExpenseDate;
        e.ExpenseCategoryId = r.ExpenseCategoryId;
        e.Description = r.Description.Trim();
        e.Amount = MoneyMath.R2(r.Amount);
        e.PaymentAccountId = r.PaymentAccountId;
        e.Reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim();
        if (r.AttachmentPath is not null) e.AttachmentPath = r.AttachmentPath;
    }

    private async Task<Expense> LoadAsync(int id, CancellationToken ct)
        => await _db.Expenses.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new BusinessRuleException("Expense not found.");
}
