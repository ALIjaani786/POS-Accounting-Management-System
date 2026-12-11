using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Accounting;

public record AccountLedger(
    int AccountId,
    string Code,
    string Name,
    AccountType Type,
    DateOnly From,
    DateOnly To,
    decimal OpeningBalance,
    IReadOnlyList<LedgerLine> Lines,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance);
