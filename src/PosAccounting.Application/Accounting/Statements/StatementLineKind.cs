namespace PosAccounting.Application.Accounting;

/// <summary>How a line on a financial statement is drawn: a heading, an account, a subtotal or a grand total.</summary>
public enum StatementLineKind
{
    Header,
    Account,
    Subtotal,
    Total
}
