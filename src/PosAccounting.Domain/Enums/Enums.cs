namespace PosAccounting.Domain.Enums;

/// <summary>The five top-level account classes of double-entry accounting.</summary>
public enum AccountType
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Revenue = 4,
    Expense = 5
}

/// <summary>Finer classification used to lay out the Balance Sheet and Profit and Loss Statement.</summary>
public enum AccountSubType
{
    None = 0,
    // Assets
    CurrentAsset = 10,
    NonCurrentAsset = 11,
    ContraAsset = 12,          // e.g. Accumulated Depreciation (credit balance)
    // Liabilities
    CurrentLiability = 20,
    NonCurrentLiability = 21,
    // Equity
    Capital = 30,
    RetainedEarnings = 31,
    CurrentYearProfit = 32,
    Drawings = 33,             // debit balance, reduces equity
    // Revenue
    OperatingRevenue = 40,
    ContraRevenue = 41,        // Sales Returns, Sales Discounts (debit balance)
    OtherIncome = 42,
    // Expenses
    CostOfSales = 50,
    OperatingExpense = 51,
    OtherExpense = 52,
    TaxExpense = 53
}

/// <summary>Used by the Cash Flow Statement to classify the other side of a cash movement.</summary>
public enum CashFlowCategory
{
    None = 0,
    Operating = 1,
    Investing = 2,
    Financing = 3
}

public enum JournalStatus
{
    Draft = 1,
    PendingApproval = 2,
    Posted = 3,
    Reversed = 4,
    Rejected = 5
}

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

public enum PaymentMethod
{
    Cash = 1,
    Card = 2,
    BankTransfer = 3,
    Cheque = 4
}

public enum PaymentDirection
{
    Received = 1,
    Paid = 2
}

public enum SaleStatus
{
    Completed = 1,
    PartiallyPaid = 2,
    Unpaid = 3,
    PartiallyReturned = 4,
    Returned = 5,
    Void = 6
}

public enum PurchaseStatus
{
    Draft = 1,
    Ordered = 2,
    PartiallyReceived = 3,
    Received = 4,
    Cancelled = 5
}

public enum PaymentStatus
{
    Unpaid = 1,
    PartiallyPaid = 2,
    Paid = 3
}

public enum StockMovementType
{
    OpeningStock = 1,
    Purchase = 2,
    Sale = 3,
    SaleReturn = 4,
    PurchaseReturn = 5,
    AdjustmentIn = 6,
    AdjustmentOut = 7,
    TransferIn = 8,
    TransferOut = 9,
    Damaged = 10
}

public enum ProductStatus
{
    Active = 1,
    Inactive = 2,
    Discontinued = 3
}

public enum ExpenseStatus
{
    Draft = 1,
    Posted = 2,
    Cancelled = 3
}

public enum PayrollStatus
{
    Draft = 1,
    Processed = 2,   // salary expense and liability posted
    Paid = 3         // liability settled from cash or bank
}

public enum AttendanceStatus
{
    Present = 1,
    Absent = 2,
    Leave = 3,
    HalfDay = 4,
    Holiday = 5
}

public enum AuditAction
{
    Create = 1,
    Update = 2,
    Delete = 3,
    Login = 4,
    Logout = 5,
    LoginFailed = 6,
    Post = 7,
    Reverse = 8,
    Approve = 9
}
