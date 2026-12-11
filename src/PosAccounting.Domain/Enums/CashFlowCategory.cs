namespace PosAccounting.Domain.Enums;

/// <summary>Used by the Cash Flow Statement to classify the other side of a cash movement.</summary>
public enum CashFlowCategory
{
    None = 0,
    Operating = 1,
    Investing = 2,
    Financing = 3
}
