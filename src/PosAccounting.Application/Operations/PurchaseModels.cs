using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record PurchaseLineRequest(int ProductId, decimal Quantity, decimal UnitCost, decimal DiscountAmount = 0, decimal TaxRate = 0);

public record CreatePurchaseRequest(
    int SupplierId,
    IReadOnlyList<PurchaseLineRequest> Lines,
    DateOnly OrderDate,
    int? WarehouseId = null,
    string? SupplierInvoiceNumber = null,
    decimal InvoiceDiscount = 0,
    decimal ShippingCost = 0,
    DateOnly? DueDate = null,
    string? Notes = null,
    bool ReceiveNow = false,
    decimal PayNow = 0,
    int? PaymentAccountId = null);

public record SupplierPaymentRequest(int SupplierId, decimal Amount, PaymentMethod Method, int? AccountId = null, int? PurchaseId = null, string? Reference = null, DateTime? Date = null, string? Notes = null);

public record PurchaseReturnLineRequest(int PurchaseItemId, decimal Quantity);

public record PurchaseReturnRequest(int PurchaseId, IReadOnlyList<PurchaseReturnLineRequest> Lines, string? Reason, int? RefundAccountId = null, DateOnly? ReturnDate = null);

public interface IPurchaseService
{
    Task<int> CreateAsync(CreatePurchaseRequest request, CancellationToken ct = default);
    /// <summary>Receives the whole order into stock and posts Inventory / Input tax against Accounts Payable.</summary>
    Task ReceiveAsync(int purchaseId, DateOnly receivedDate, CancellationToken ct = default);
    Task CancelAsync(int purchaseId, CancellationToken ct = default);
    Task<int> PaySupplierAsync(SupplierPaymentRequest request, CancellationToken ct = default);
    Task<ReturnResult> CreateReturnAsync(PurchaseReturnRequest request, CancellationToken ct = default);
}
