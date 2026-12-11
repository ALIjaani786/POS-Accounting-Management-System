namespace PosAccounting.Application.Operations;

public record PurchaseReturnLineRequest(int PurchaseItemId, decimal Quantity);
