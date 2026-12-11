using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record AdjustmentLine(int ProductId, decimal Quantity, decimal? UnitCost = null);
