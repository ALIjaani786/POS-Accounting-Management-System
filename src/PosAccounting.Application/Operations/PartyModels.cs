namespace PosAccounting.Application.Operations;

public record PartyLedgerLine(DateOnly Date, string EntryNumber, int JournalEntryId, string Description, string? Reference, decimal Debit, decimal Credit, decimal Balance);

/// <summary>Customer and supplier balances, always calculated from posted AR / AP lines.</summary>
public interface IPartyBalanceService
{
    Task<decimal> CustomerBalanceAsync(int customerId, CancellationToken ct = default);
    Task<Dictionary<int, decimal>> CustomerBalancesAsync(CancellationToken ct = default);
    Task<decimal> SupplierBalanceAsync(int supplierId, CancellationToken ct = default);
    Task<Dictionary<int, decimal>> SupplierBalancesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<PartyLedgerLine>> CustomerStatementAsync(int customerId, CancellationToken ct = default);
    Task<IReadOnlyList<PartyLedgerLine>> SupplierStatementAsync(int supplierId, CancellationToken ct = default);
}
