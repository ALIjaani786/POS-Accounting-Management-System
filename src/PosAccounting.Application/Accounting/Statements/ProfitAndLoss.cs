namespace PosAccounting.Application.Accounting;

public record ProfitAndLoss(
    DateOnly From,
    DateOnly To,
    DateOnly? CompareFrom,
    DateOnly? CompareTo,
    IReadOnlyList<StatementLine> Lines,
    decimal NetSales,
    decimal GrossProfit,
    decimal NetProfit,
    decimal? ComparativeNetProfit);
