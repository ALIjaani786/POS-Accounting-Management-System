namespace PosAccounting.Domain.Enums;

/// <summary>Where a journal entry came from, so the ledger can link back to the original document.</summary>
public enum JournalSourceType
{
    Manual = 1,
    Sale = 2,
    SaleReturn = 3,
    Purchase = 4,
    PurchaseReturn = 5,
    CustomerPayment = 6,
    SupplierPayment = 7,
    Expense = 8,
    Payroll = 9,
    PayrollPayment = 10,
    StockAdjustment = 11,
    OpeningBalance = 12,
    Reversal = 13,
    YearEndClosing = 14
}
