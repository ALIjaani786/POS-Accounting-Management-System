using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record CustomerPaymentRequest(int CustomerId, decimal Amount, PaymentMethod Method, int? AccountId = null, int? SaleId = null, string? Reference = null, DateTime? Date = null, string? Notes = null);
