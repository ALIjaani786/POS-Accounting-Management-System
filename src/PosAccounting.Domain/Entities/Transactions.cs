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

public class SaleItem
{
    public int Id { get; set; }
    public int SaleId { get; set; }
    public Sale? Sale { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public string ProductName { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    /// <summary>Share of the invoice-level discount allocated to this line.</summary>
    public decimal InvoiceDiscountShare { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    public decimal UnitCost { get; set; }
    public decimal ReturnedQuantity { get; set; }
}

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

public class SalesReturnItem
{
    public int Id { get; set; }
    public int SalesReturnId { get; set; }
    public SalesReturn? SalesReturn { get; set; }
    public int SaleItemId { get; set; }
    public SaleItem? SaleItem { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    public decimal UnitCost { get; set; }
    public bool Restock { get; set; } = true;
}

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

public class PurchaseItem
{
    public int Id { get; set; }
    public int PurchaseId { get; set; }
    public Purchase? Purchase { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    /// <summary>Unit cost after invoice discount and shipping are spread over the lines. This is what enters inventory.</summary>
    public decimal LandedUnitCost { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
}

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

public class PurchaseReturnItem
{
    public int Id { get; set; }
    public int PurchaseReturnId { get; set; }
    public PurchaseReturn? PurchaseReturn { get; set; }
    public int PurchaseItemId { get; set; }
    public PurchaseItem? PurchaseItem { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
}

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

public class ExpenseCategory : BaseEntity
{
    public string Name { get; set; } = "";
    /// <summary>The expense account this category posts to.</summary>
    public int AccountId { get; set; }
    public Account? Account { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Expense : BaseEntity
{
    public string ExpenseNumber { get; set; } = "";
    public DateOnly ExpenseDate { get; set; }
    public int ExpenseCategoryId { get; set; }
    public ExpenseCategory? ExpenseCategory { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    /// <summary>Cash or bank account the expense was paid from.</summary>
    public int PaymentAccountId { get; set; }
    public Account? PaymentAccount { get; set; }
    public string? Reference { get; set; }
    public string? AttachmentPath { get; set; }
    public ExpenseStatus Status { get; set; } = ExpenseStatus.Draft;
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
}

public class PayrollRun : BaseEntity
{
    public string PayrollNumber { get; set; } = "";
    public int Year { get; set; }
    public int Month { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public PayrollStatus Status { get; set; } = PayrollStatus.Draft;
    public decimal TotalGross { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal TotalNet { get; set; }
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public int? PaymentJournalEntryId { get; set; }
    public JournalEntry? PaymentJournalEntry { get; set; }
    public int? PaymentAccountId { get; set; }
    public Account? PaymentAccount { get; set; }
    public DateOnly? PaidDate { get; set; }
    public ICollection<PayrollDetail> Details { get; set; } = new List<PayrollDetail>();
}

public class PayrollDetail
{
    public int Id { get; set; }
    public int PayrollRunId { get; set; }
    public PayrollRun? PayrollRun { get; set; }
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public int DaysPresent { get; set; }
    public int DaysAbsent { get; set; }
    public decimal BasicSalary { get; set; }
    public decimal Allowances { get; set; }
    public decimal OvertimeHours { get; set; }
    public decimal OvertimeAmount { get; set; }
    public decimal GrossPay { get; set; }
    public decimal Deductions { get; set; }
    public decimal NetPay { get; set; }
    public string? Notes { get; set; }
}
