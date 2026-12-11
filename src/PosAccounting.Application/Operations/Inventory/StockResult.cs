using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record StockResult(decimal UnitCost, decimal QuantityAfter, decimal AverageCostAfter);
