namespace PosAccounting.Application.Accounting;

public record CashFlowStatement(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<StatementLine> Lines,
    decimal OpeningCash,
    decimal NetOperating,
    decimal NetInvesting,
    decimal NetFinancing,
    decimal ClosingCash)
{
    public decimal NetChange => NetOperating + NetInvesting + NetFinancing;
    /// <summary>Opening cash plus the net change must equal the cash and bank balances at the end date.</summary>
    public bool Reconciles => OpeningCash + NetChange == ClosingCash;
}
