using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>Money received from customers or paid to suppliers and employees.</summary>
public class Payment : BaseEntity
{
    public string PaymentNumber { get; set; } = "";
    public DateTime PaymentDate { get; set; }
    public PaymentDirection Direction { get; set; }
    public PaymentMethod Method { get; set; }
    public decimal Amount { get; set; }
    /// <summary>The cash or bank account the money moved through.</summary>
    public int AccountId { get; set; }
    public Account? Account { get; set; }
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public int? SaleId { get; set; }
    public Sale? Sale { get; set; }
    public int? PurchaseId { get; set; }
    public Purchase? Purchase { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
}
