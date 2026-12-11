namespace PosAccounting.Application.Accounting;

/// <summary>
/// Builds the general ledger and the financial statements. Every figure is calculated from posted
/// journal lines (status Posted or Reversed), so the statements always agree with each other.
/// </summary>
public interface IFinancialStatementService
{
    Task<TrialBalance> TrialBalanceAsync(DateOnly asOf, CancellationToken ct = default);
    Task<ProfitAndLoss> ProfitAndLossAsync(DateOnly from, DateOnly to, DateOnly? compareFrom = null, DateOnly? compareTo = null, CancellationToken ct = default);
    Task<BalanceSheet> BalanceSheetAsync(DateOnly asOf, DateOnly? compareAsOf = null, CancellationToken ct = default);
    Task<CashFlowStatement> CashFlowAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
    Task<AccountLedger> LedgerAsync(int accountId, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>
    /// Closes a fiscal year: posts a closing entry that moves the year's profit or loss from the revenue and
    /// expense accounts to Retained Earnings, then locks every period of the year.
    /// </summary>
    Task<int> CloseFiscalYearAsync(int fiscalYearId, CancellationToken ct = default);
}
