using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class PurchaseReturn : BaseEntity
{
    public string ReturnNumber { get; set; } = "";
    public DateOnly ReturnDate { get; set; }
    public int PurchaseId { get; set; }
    public Purchase? Purchase { get; set; }
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public string? Reason { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal RefundReceived { get; set; }
    public decimal CreditedAmount { get; set; }
    public int? RefundAccountId { get; set; }
    public Account? RefundAccount { get; set; }
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public ICollection<PurchaseReturnItem> Items { get; set; } = new List<PurchaseReturnItem>();
}
