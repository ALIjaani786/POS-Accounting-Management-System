using PosAccounting.Domain.Entities;

namespace PosAccounting.Application.Accounting;

/// <summary>
/// The single gateway for writing to the general ledger. Every module (POS, purchases, expenses,
/// payroll, manual journals) goes through here, so the double-entry rules are enforced in one place.
/// </summary>
public interface IJournalPostingService
{
    /// <summary>Validates and immediately posts an entry. Used for automatic entries from business documents.</summary>
    Task<JournalEntry> PostAsync(JournalEntryRequest request, CancellationToken ct = default);

    /// <summary>Saves a manual entry as a draft. Drafts can be edited until they are submitted.</summary>
    Task<JournalEntry> CreateDraftAsync(JournalEntryRequest request, CancellationToken ct = default);

    /// <summary>Replaces the lines of a draft or rejected entry.</summary>
    Task<JournalEntry> UpdateDraftAsync(int journalEntryId, JournalEntryRequest request, CancellationToken ct = default);

    Task SubmitForApprovalAsync(int journalEntryId, CancellationToken ct = default);

    /// <summary>Approves and posts a draft or pending entry after re-validating it.</summary>
    Task<JournalEntry> ApproveAndPostAsync(int journalEntryId, CancellationToken ct = default);

    Task RejectAsync(int journalEntryId, string reason, CancellationToken ct = default);

    /// <summary>Posts a mirror-image entry that cancels a posted entry, and marks the original as reversed.</summary>
    Task<JournalEntry> ReverseAsync(int journalEntryId, DateOnly reversalDate, string reason, CancellationToken ct = default);

    /// <summary>Finds a system control account by key, e.g. <see cref="SystemAccounts.Cash"/>.</summary>
    Task<int> GetSystemAccountIdAsync(string systemKey, CancellationToken ct = default);
}
