using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class Sale : BaseEntity
{
    public string InvoiceNumber { get; set; } = "";
    public DateTime SaleDate { get; set; }
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    /// <summary>Sum of quantity x unit price before any discount.</summary>
    public decimal SubTotal { get; set; }
    public decimal ItemDiscountTotal { get; set; }
    public decimal InvoiceDiscount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal ChangeGiven { get; set; }
    /// <summary>Value of returns credited against this invoice's unpaid balance (not refunded in cash).</summary>
    public decimal ReturnCreditAmount { get; set; }
    /// <summary>Cost of goods sold at the time of sale (weighted average cost snapshot).</summary>
    public decimal CostOfGoodsSold { get; set; }
    public SaleStatus Status { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    public string? CashierId { get; set; }
    public string? CashierName { get; set; }
    public string? Notes { get; set; }
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public ICollection<SaleItem> Items { get; set; } = new List<SaleItem>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();

    public decimal BalanceDue => GrandTotal - PaidAmount - ReturnCreditAmount;
}
