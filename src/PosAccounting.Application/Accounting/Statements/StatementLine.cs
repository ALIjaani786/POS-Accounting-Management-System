namespace PosAccounting.Application.Accounting;

/// <summary>
/// One line of a financial statement. <see cref="AccountId"/> is set for account lines so the
/// screen can drill down to the ledger. <see cref="Comparative"/> holds the comparison period's figure.
/// </summary>
public record StatementLine(
    string Label,
    decimal? Amount,
    decimal? Comparative = null,
    StatementLineKind Kind = StatementLineKind.Account,
    int? AccountId = null,
    string? Code = null,
    int Indent = 1);
