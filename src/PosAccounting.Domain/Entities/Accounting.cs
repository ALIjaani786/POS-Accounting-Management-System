using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>
/// An account in the hierarchical Chart of Accounts. Group (header) accounts only total their
/// children and can never receive postings. Balances are never stored here: they are always
/// calculated from posted journal entry lines.
/// </summary>
public class Account : BaseEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AccountType Type { get; set; }
    public AccountSubType SubType { get; set; }
    public CashFlowCategory CashFlowCategory { get; set; }
    public int? ParentId { get; set; }
    public Account? Parent { get; set; }
    public ICollection<Account> Children { get; set; } = new List<Account>();
    public bool IsGroup { get; set; }
    /// <summary>True for Cash in Hand and bank accounts; drives payment pickers and the Cash Flow Statement.</summary>
    public bool IsCashOrBank { get; set; }
    /// <summary>System accounts are used by automatic postings and cannot be deleted or reclassified.</summary>
    public bool IsSystem { get; set; }
    /// <summary>Stable key that services use to find control accounts (e.g. "CASH", "AR"), independent of the code.</summary>
    public string? SystemKey { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Description { get; set; }

    /// <summary>Assets and expenses increase with debits; the rest increase with credits.</summary>
    public bool IsDebitNormal => Type is AccountType.Asset or AccountType.Expense;
}

public class FiscalYear : BaseEntity
{
    public string Name { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsClosed { get; set; }
    public ICollection<AccountingPeriod> Periods { get; set; } = new List<AccountingPeriod>();
}

public class AccountingPeriod : BaseEntity
{
    public int FiscalYearId { get; set; }
    public FiscalYear? FiscalYear { get; set; }
    public string Name { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public bool IsClosed { get; set; }
}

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

public class JournalEntryLine
{
    public int Id { get; set; }
    public int JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public int AccountId { get; set; }
    public Account? Account { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Description { get; set; }
    /// <summary>Sub-ledger tags so customer and supplier balances reconcile to their control accounts.</summary>
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public int? EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public int LineOrder { get; set; }
}
