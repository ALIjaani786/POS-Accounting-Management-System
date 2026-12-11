namespace PosAccounting.Domain.Enums;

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
