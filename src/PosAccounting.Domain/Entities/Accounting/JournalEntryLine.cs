using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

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
