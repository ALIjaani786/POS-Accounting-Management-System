using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public interface ISalesService
{
    Task<SaleResult> CreateSaleAsync(CreateSaleRequest request, CancellationToken ct = default);
    Task<ReturnResult> CreateReturnAsync(SalesReturnRequest request, CancellationToken ct = default);
    Task<int> ReceivePaymentAsync(CustomerPaymentRequest request, CancellationToken ct = default);
}
