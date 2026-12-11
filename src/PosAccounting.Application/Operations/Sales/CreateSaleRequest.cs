using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record CreateSaleRequest(
    IReadOnlyList<SaleLineRequest> Lines,
    IReadOnlyList<TenderRequest> Payments,
    int? CustomerId = null,
    int? WarehouseId = null,
    decimal InvoiceDiscount = 0,
    string? Notes = null,
    DateTime? SaleDate = null);
