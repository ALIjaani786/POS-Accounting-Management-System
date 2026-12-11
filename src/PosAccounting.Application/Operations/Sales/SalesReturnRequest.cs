using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

/// <summary>
/// The return value first reduces any unpaid balance on the invoice; only the rest is refunded,
/// from <paramref name="RefundAccountId"/> (cash drawer if null).
/// </summary>
public record SalesReturnRequest(int SaleId, IReadOnlyList<ReturnLineRequest> Lines, string? Reason, int? RefundAccountId = null, DateTime? ReturnDate = null);
