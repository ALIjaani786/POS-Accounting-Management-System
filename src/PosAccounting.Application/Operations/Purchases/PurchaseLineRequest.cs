using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record PurchaseLineRequest(int ProductId, decimal Quantity, decimal UnitCost, decimal DiscountAmount = 0, decimal TaxRate = 0);
