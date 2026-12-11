using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

/// <summary>A payment taken at the till. For cash, Amount is what the customer handed over; change is worked out.</summary>
public record TenderRequest(PaymentMethod Method, decimal Amount, int? AccountId = null, string? Reference = null);
