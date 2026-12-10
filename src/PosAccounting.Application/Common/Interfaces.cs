namespace PosAccounting.Application.Common;

public interface ICurrentUserService
{
    string? UserId { get; }
    string? UserName { get; }
    string? IpAddress { get; }
}

/// <summary>Allocates sequential document numbers (INV-000001, JV-000001 ...) safely under concurrency.</summary>
public interface IDocumentNumberService
{
    Task<string> NextAsync(string key, CancellationToken ct = default);
}

public static class DocumentKeys
{
    public const string Journal = "JV";
    public const string Sale = "INV";
    public const string SalesReturn = "SR";
    public const string Purchase = "PO";
    public const string PurchaseReturn = "PR";
    public const string Payment = "PAY";
    public const string Receipt = "RCV";
    public const string Expense = "EXP";
    public const string Payroll = "PRL";
    public const string StockAdjustment = "ADJ";
    public const string Customer = "CUS";
    public const string Supplier = "SUP";
    public const string Employee = "EMP";
}
