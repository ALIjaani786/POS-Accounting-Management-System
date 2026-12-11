namespace PosAccounting.Application.Accounting;

public record BalanceSheet(
    DateOnly AsOf,
    DateOnly? CompareAsOf,
    IReadOnlyList<StatementLine> Lines,
    decimal TotalAssets,
    decimal TotalLiabilities,
    decimal TotalEquity,
    decimal? ComparativeTotalAssets,
    decimal? ComparativeLiabilitiesAndEquity,
    IReadOnlyList<string> Diagnostics)
{
    public decimal Difference => TotalAssets - (TotalLiabilities + TotalEquity);
    public bool IsBalanced => Difference == 0;
}
