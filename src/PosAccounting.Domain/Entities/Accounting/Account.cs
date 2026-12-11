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
