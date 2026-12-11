using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class Purchase : BaseEntity
{
    public string PurchaseNumber { get; set; } = "";
    public DateOnly OrderDate { get; set; }
    public DateOnly? ReceivedDate { get; set; }
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public string? SupplierInvoiceNumber { get; set; }
    public decimal SubTotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal ShippingCost { get; set; }
    public decimal GrandTotal { get; set; }
    public decimal PaidAmount { get; set; }
    /// <summary>Value of returns credited against this purchase's unpaid balance.</summary>
    public decimal ReturnCreditAmount { get; set; }
    public PurchaseStatus Status { get; set; } = PurchaseStatus.Draft;
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;
    public DateOnly? DueDate { get; set; }
    public string? Notes { get; set; }
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public ICollection<PurchaseItem> Items { get; set; } = new List<PurchaseItem>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();

    public decimal BalanceDue => GrandTotal - PaidAmount - ReturnCreditAmount;
}
