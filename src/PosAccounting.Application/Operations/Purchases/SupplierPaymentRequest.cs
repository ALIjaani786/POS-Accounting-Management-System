using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record SupplierPaymentRequest(int SupplierId, decimal Amount, PaymentMethod Method, int? AccountId = null, int? PurchaseId = null, string? Reference = null, DateTime? Date = null, string? Notes = null);
