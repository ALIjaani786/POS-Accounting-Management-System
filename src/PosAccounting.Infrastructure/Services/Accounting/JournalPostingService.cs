using Microsoft.EntityFrameworkCore;
using PosAccounting.Application.Accounting;
using PosAccounting.Application.Common;
using PosAccounting.Domain.Common;
using PosAccounting.Domain.Entities;
using PosAccounting.Domain.Enums;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Infrastructure.Services;

public class JournalPostingService : IJournalPostingService
{
    private readonly AppDbContext _db;
    private readonly IDocumentNumberService _numbers;
    private readonly ICurrentUserService _user;

    public JournalPostingService(AppDbContext db, IDocumentNumberService numbers, ICurrentUserService user)
    {
        _db = db;
        _numbers = numbers;
        _user = user;
    }

    public Task<JournalEntry> PostAsync(JournalEntryRequest request, CancellationToken ct = default)
        => InTransaction(async () =>
        {
            var entry = await BuildAsync(request, ct);
            entry.Status = JournalStatus.Draft;
            _db.JournalEntries.Add(entry);
            await _db.SaveChangesAsync(ct);
            await MarkPostedAsync(entry, approved: false, ct);
            return entry;
        }, ct);

    public Task<JournalEntry> CreateDraftAsync(JournalEntryRequest request, CancellationToken ct = default)
        => InTransaction(async () =>
        {
            var entry = await BuildAsync(request with { SourceType = JournalSourceType.Manual }, ct);
            entry.Status = JournalStatus.Draft;
            _db.JournalEntries.Add(entry);
            await _db.SaveChangesAsync(ct);
            return entry;
        }, ct);

    public Task<JournalEntry> UpdateDraftAsync(int journalEntryId, JournalEntryRequest request, CancellationToken ct = default)
        => InTransaction(async () =>
        {
            var entry = await LoadAsync(journalEntryId, ct);
            if (entry.Status is not (JournalStatus.Draft or JournalStatus.Rejected))
                throw new BusinessRuleException($"Only draft or rejected entries can be edited. {entry.EntryNumber} is {entry.Status}.");

            var rebuilt = await BuildAsync(request, ct);
            _db.JournalEntryLines.RemoveRange(entry.Lines);
            entry.Lines.Clear();
            foreach (var l in rebuilt.Lines) entry.Lines.Add(l);
            entry.EntryDate = rebuilt.EntryDate;
            entry.Description = rebuilt.Description;
            entry.Reference = rebuilt.Reference;
            entry.Status = JournalStatus.Draft;
            await _db.SaveChangesAsync(ct);
            return entry;
        }, ct);

    public async Task SubmitForApprovalAsync(int journalEntryId, CancellationToken ct = default)
    {
        var entry = await LoadAsync(journalEntryId, ct);
        if (entry.Status is not (JournalStatus.Draft or JournalStatus.Rejected))
            throw new BusinessRuleException($"{entry.EntryNumber} cannot be submitted because it is {entry.Status}.");
        await ValidateAsync(entry.EntryDate, entry.Lines.Select(ToRequest).ToList(), ct);
        entry.Status = JournalStatus.PendingApproval;
        await _db.SaveChangesAsync(ct);
    }

    public Task<JournalEntry> ApproveAndPostAsync(int journalEntryId, CancellationToken ct = default)
        => InTransaction(async () =>
        {
            var entry = await LoadAsync(journalEntryId, ct);
            if (entry.Status is not (JournalStatus.Draft or JournalStatus.PendingApproval))
                throw new BusinessRuleException($"{entry.EntryNumber} cannot be posted because it is {entry.Status}.");
            await ValidateAsync(entry.EntryDate, entry.Lines.Select(ToRequest).ToList(), ct);
            await MarkPostedAsync(entry, approved: true, ct);
            return entry;
        }, ct);

    public async Task RejectAsync(int journalEntryId, string reason, CancellationToken ct = default)
    {
        var entry = await LoadAsync(journalEntryId, ct);
        if (entry.Status != JournalStatus.PendingApproval)
            throw new BusinessRuleException($"Only entries pending approval can be rejected. {entry.EntryNumber} is {entry.Status}.");
        entry.Status = JournalStatus.Rejected;
        entry.Reference = Truncate($"Rejected: {reason}", 100);
        await _db.SaveChangesAsync(ct);
    }

    public Task<JournalEntry> ReverseAsync(int journalEntryId, DateOnly reversalDate, string reason, CancellationToken ct = default)
        => InTransaction(async () =>
        {
            var original = await LoadAsync(journalEntryId, ct);
            if (original.Status != JournalStatus.Posted)
                throw new BusinessRuleException(original.Status == JournalStatus.Reversed
                    ? $"{original.EntryNumber} has already been reversed."
                    : $"Only posted entries can be reversed. {original.EntryNumber} is {original.Status}.");
            if (reversalDate < original.EntryDate)
                throw new BusinessRuleException("The reversal date cannot be earlier than the original entry date.");

            var mirror = original.Lines.OrderBy(l => l.LineOrder)
                .Select(l => new JournalLineRequest(l.AccountId, l.Credit, l.Debit,
                    l.Description, l.CustomerId, l.SupplierId, l.EmployeeId))
                .ToList();
            var reversal = await BuildAsync(new JournalEntryRequest(
                reversalDate,
                Truncate($"Reversal of {original.EntryNumber}: {reason}", 500),
                mirror,
                JournalSourceType.Reversal,
                original.Id,
                original.EntryNumber), ct);
            reversal.ReversalOfId = original.Id;
            reversal.Status = JournalStatus.Draft;
            _db.JournalEntries.Add(reversal);
            await _db.SaveChangesAsync(ct);
            await MarkPostedAsync(reversal, approved: false, ct);

            original.Status = JournalStatus.Reversed;
            original.ReversedById = reversal.Id;
            await _db.SaveChangesAsync(ct);

            _db.AuditLogs.Add(new AuditLog
            {
                Timestamp = DateTime.UtcNow,
                Action = AuditAction.Reverse,
                EntityName = nameof(JournalEntry),
                EntityId = original.Id.ToString(),
                UserId = _user.UserId,
                UserName = _user.UserName,
                IpAddress = _user.IpAddress,
                NewValues = $"{{\"ReversedBy\":\"{reversal.EntryNumber}\"}}"
            });
            await _db.SaveChangesAsync(ct);
            return reversal;
        }, ct);

    public async Task<int> GetSystemAccountIdAsync(string systemKey, CancellationToken ct = default)
    {
        var id = await _db.Accounts.Where(a => a.SystemKey == systemKey && a.IsActive)
            .Select(a => (int?)a.Id).FirstOrDefaultAsync(ct);
        return id ?? throw new BusinessRuleException($"System account '{systemKey}' is missing or inactive. Check the chart of accounts.");
    }

    // ---------------------------------------------------------------------

    private async Task MarkPostedAsync(JournalEntry entry, bool approved, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        entry.Status = JournalStatus.Posted;
        entry.PostedAt = now;
        entry.PostedBy = _user.UserName ?? "system";
        if (approved)
        {
            entry.ApprovedAt = now;
            entry.ApprovedBy = _user.UserName ?? "system";
        }
        // The database trigger re-checks the balance on this status change.
        await _db.SaveChangesAsync(ct);
    }

    private async Task<JournalEntry> BuildAsync(JournalEntryRequest request, CancellationToken ct)
    {
        await ValidateAsync(request.EntryDate, request.Lines, ct);
        if (string.IsNullOrWhiteSpace(request.Description))
            throw new BusinessRuleException("A journal entry needs a description.");

        var entry = new JournalEntry
        {
            EntryNumber = await _numbers.NextAsync(DocumentKeys.Journal, ct),
            EntryDate = request.EntryDate,
            Description = Truncate(request.Description.Trim(), 500),
            Reference = request.Reference is null ? null : Truncate(request.Reference, 100),
            SourceType = request.SourceType,
            SourceId = request.SourceId,
        };
        var order = 0;
        foreach (var l in request.Lines)
        {
            entry.Lines.Add(new JournalEntryLine
            {
                AccountId = l.AccountId,
                Debit = Math.Round(l.Debit, 2, MidpointRounding.AwayFromZero),
                Credit = Math.Round(l.Credit, 2, MidpointRounding.AwayFromZero),
                Description = l.Description is null ? null : Truncate(l.Description, 500),
                CustomerId = l.CustomerId,
                SupplierId = l.SupplierId,
                EmployeeId = l.EmployeeId,
                LineOrder = order++,
            });
        }
        return entry;
    }

    /// <summary>All double-entry rules live here.</summary>
    private async Task ValidateAsync(DateOnly date, IReadOnlyList<JournalLineRequest> lines, CancellationToken ct)
    {
        if (lines.Count < 2)
            throw new BusinessRuleException("A journal entry needs at least two lines.");

        foreach (var l in lines)
        {
            if (l.Debit < 0 || l.Credit < 0)
                throw new BusinessRuleException("Debit and credit amounts cannot be negative.");
            if (l.Debit > 0 && l.Credit > 0)
                throw new BusinessRuleException("A line can have a debit or a credit, not both.");
            if (Math.Round(l.Debit, 2) == 0 && Math.Round(l.Credit, 2) == 0)
                throw new BusinessRuleException("Every line needs a debit or a credit amount.");
        }

        var totalDebit = lines.Sum(l => Math.Round(l.Debit, 2, MidpointRounding.AwayFromZero));
        var totalCredit = lines.Sum(l => Math.Round(l.Credit, 2, MidpointRounding.AwayFromZero));
        if (totalDebit != totalCredit)
            throw new BusinessRuleException(
                $"The entry is not balanced: debits {totalDebit:N2} and credits {totalCredit:N2} differ by {Math.Abs(totalDebit - totalCredit):N2}.");

        var ids = lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await _db.Accounts.Where(a => ids.Contains(a.Id))
            .Select(a => new { a.Id, a.Code, a.Name, a.IsGroup, a.IsActive, a.SubType }).ToListAsync(ct);
        foreach (var id in ids)
        {
            var a = accounts.FirstOrDefault(x => x.Id == id)
                    ?? throw new BusinessRuleException($"Account {id} does not exist.");
            if (a.IsGroup)
                throw new BusinessRuleException($"{a.Code} {a.Name} is a group account. Post to one of its sub-accounts instead.");
            if (!a.IsActive)
                throw new BusinessRuleException($"{a.Code} {a.Name} is inactive.");
            // Current Year Profit is never posted to: the Balance Sheet works it out from the
            // revenue and expense accounts, so a posting here would count the profit twice.
            if (a.SubType == AccountSubType.CurrentYearProfit)
                throw new BusinessRuleException($"{a.Code} {a.Name} is calculated from revenue and expenses and cannot be posted to. Use Retained Earnings for prior-year adjustments.");
        }

        var period = await _db.AccountingPeriods.Include(p => p.FiscalYear)
            .Where(p => p.StartDate <= date && p.EndDate >= date)
            .Select(p => new { p.Name, p.IsClosed, YearClosed = p.FiscalYear!.IsClosed })
            .FirstOrDefaultAsync(ct);
        if (period is null)
            throw new BusinessRuleException($"No accounting period covers {date:dd MMM yyyy}. Open a fiscal year for that date first.");
        if (period.IsClosed || period.YearClosed)
            throw new BusinessRuleException($"The accounting period {period.Name} is closed, so nothing can be posted on {date:dd MMM yyyy}.");
    }

    private async Task<JournalEntry> LoadAsync(int id, CancellationToken ct)
        => await _db.JournalEntries.Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == id, ct)
           ?? throw new BusinessRuleException($"Journal entry {id} was not found.");

    private static JournalLineRequest ToRequest(JournalEntryLine l)
        => new(l.AccountId, l.Debit, l.Credit, l.Description, l.CustomerId, l.SupplierId, l.EmployeeId);

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    /// <summary>Joins the caller's transaction if there is one, otherwise runs in its own.</summary>
    private async Task<T> InTransaction<T>(Func<Task<T>> work, CancellationToken ct)
    {
        if (_db.Database.CurrentTransaction is not null) return await work();
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var result = await work();
            await tx.CommitAsync(ct);
            return result;
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            _db.ChangeTracker.Clear();
            throw;
        }
    }
}
