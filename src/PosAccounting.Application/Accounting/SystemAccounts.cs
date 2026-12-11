namespace PosAccounting.Application.Accounting;

/// <summary>
/// Keys of the control accounts that automatic postings use. Accounts are looked up by key rather
/// than code, so administrators can renumber the chart of accounts safely.
/// </summary>
public static class SystemAccounts
{
    public const string Cash = "CASH";
    public const string Bank = "BANK";
    public const string AccountsReceivable = "AR";
    public const string Inventory = "INVENTORY";
    public const string InputTax = "INPUT_TAX";
    public const string AccountsPayable = "AP";
    public const string SalesTaxPayable = "TAX_PAYABLE";
    public const string SalariesPayable = "SALARIES_PAYABLE";
    public const string PayrollDeductionsPayable = "PAYROLL_DEDUCTIONS";
    public const string OwnersCapital = "CAPITAL";
    public const string RetainedEarnings = "RETAINED_EARNINGS";
    public const string CurrentYearProfit = "CURRENT_YEAR_PROFIT";
    public const string Drawings = "DRAWINGS";
    public const string SalesRevenue = "SALES";
    public const string SalesReturns = "SALES_RETURNS";
    public const string OtherIncome = "OTHER_INCOME";
    public const string CostOfGoodsSold = "COGS";
    public const string InventoryAdjustments = "INVENTORY_ADJUSTMENTS";
    public const string SalaryExpense = "SALARY_EXPENSE";
}
