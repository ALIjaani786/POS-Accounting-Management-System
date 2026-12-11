using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record PurchaseReturnRequest(int PurchaseId, IReadOnlyList<PurchaseReturnLineRequest> Lines, string? Reason, int? RefundAccountId = null, DateOnly? ReturnDate = null);
