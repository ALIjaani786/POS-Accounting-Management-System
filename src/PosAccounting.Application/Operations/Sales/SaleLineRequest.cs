namespace PosAccounting.Application.Operations;

public record SaleLineRequest(int ProductId, decimal Quantity, decimal? UnitPrice = null, decimal DiscountAmount = 0);
