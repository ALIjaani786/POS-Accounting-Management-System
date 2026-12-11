using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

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
