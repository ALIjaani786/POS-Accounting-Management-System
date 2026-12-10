using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record SaleLineRequest(int ProductId, decimal Quantity, decimal? UnitPrice = null, decimal DiscountAmount = 0);

/// <summary>A payment taken at the till. For cash, Amount is what the customer handed over; change is worked out.</summary>
public record TenderRequest(PaymentMethod Method, decimal Amount, int? AccountId = null, string? Reference = null);

public record CreateSaleRequest(
    IReadOnlyList<SaleLineRequest> Lines,
    IReadOnlyList<TenderRequest> Payments,
    int? CustomerId = null,
    int? WarehouseId = null,
    decimal InvoiceDiscount = 0,
    string? Notes = null,
    DateTime? SaleDate = null);

public record SaleResult(int SaleId, string InvoiceNumber, decimal GrandTotal, decimal Paid, decimal Change, decimal BalanceDue);

public record ReturnLineRequest(int SaleItemId, decimal Quantity, bool Restock = true);

/// <summary>
/// The return value first reduces any unpaid balance on the invoice; only the rest is refunded,
/// from <paramref name="RefundAccountId"/> (cash drawer if null).
/// </summary>
public record SalesReturnRequest(int SaleId, IReadOnlyList<ReturnLineRequest> Lines, string? Reason, int? RefundAccountId = null, DateTime? ReturnDate = null);

public record ReturnResult(int ReturnId, string ReturnNumber, decimal Total, decimal Refunded, decimal Credited);

public record CustomerPaymentRequest(int CustomerId, decimal Amount, PaymentMethod Method, int? AccountId = null, int? SaleId = null, string? Reference = null, DateTime? Date = null, string? Notes = null);

public interface ISalesService
{
    Task<SaleResult> CreateSaleAsync(CreateSaleRequest request, CancellationToken ct = default);
    Task<ReturnResult> CreateReturnAsync(SalesReturnRequest request, CancellationToken ct = default);
    Task<int> ReceivePaymentAsync(CustomerPaymentRequest request, CancellationToken ct = default);
}
