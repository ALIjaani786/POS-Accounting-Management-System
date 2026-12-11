using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class SalesReturn : BaseEntity
{
    public string ReturnNumber { get; set; } = "";
    public DateTime ReturnDate { get; set; }
    public int SaleId { get; set; }
    public Sale? Sale { get; set; }
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public string? Reason { get; set; }
    public decimal SubTotal { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal CostOfGoodsReturned { get; set; }
    /// <summary>Paid out in cash or to the bank.</summary>
    public decimal RefundAmount { get; set; }
    /// <summary>Credited against the invoice's unpaid balance.</summary>
    public decimal CreditedAmount { get; set; }
    public int? RefundAccountId { get; set; }
    public Account? RefundAccount { get; set; }
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public ICollection<SalesReturnItem> Items { get; set; } = new List<SalesReturnItem>();
}
