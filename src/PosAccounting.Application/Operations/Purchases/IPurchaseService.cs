using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public interface IPurchaseService
{
    Task<int> CreateAsync(CreatePurchaseRequest request, CancellationToken ct = default);
    /// <summary>Receives the whole order into stock and posts Inventory / Input tax against Accounts Payable.</summary>
    Task ReceiveAsync(int purchaseId, DateOnly receivedDate, CancellationToken ct = default);
    Task CancelAsync(int purchaseId, CancellationToken ct = default);
    Task<int> PaySupplierAsync(SupplierPaymentRequest request, CancellationToken ct = default);
    Task<ReturnResult> CreateReturnAsync(PurchaseReturnRequest request, CancellationToken ct = default);
}
