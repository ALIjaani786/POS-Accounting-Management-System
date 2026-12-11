using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>
/// A journal entry. Once posted it is immutable: corrections are made with a reversal entry.
/// The database enforces this with a trigger as a second line of defence.
/// </summary>
public class JournalEntry : BaseEntity
{
    public string EntryNumber { get; set; } = "";
    public DateOnly EntryDate { get; set; }
    public string Description { get; set; } = "";
    public string? Reference { get; set; }
    public JournalSourceType SourceType { get; set; }
    /// <summary>Id of the source document (sale, purchase, expense ...) for drill-down.</summary>
    public int? SourceId { get; set; }
    public JournalStatus Status { get; set; } = JournalStatus.Draft;
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? PostedBy { get; set; }
    public DateTime? PostedAt { get; set; }
    public int? ReversalOfId { get; set; }
    public JournalEntry? ReversalOf { get; set; }
    public int? ReversedById { get; set; }
    public JournalEntry? ReversedBy { get; set; }
    public ICollection<JournalEntryLine> Lines { get; set; } = new List<JournalEntryLine>();

    public decimal TotalDebit => Lines.Sum(l => l.Debit);
    public decimal TotalCredit => Lines.Sum(l => l.Credit);
}
