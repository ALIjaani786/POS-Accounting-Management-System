using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

public record StockAdjustmentRequest(
    DateOnly Date,
    StockMovementType Type,
    int WarehouseId,
    IReadOnlyList<AdjustmentLine> Lines,
    string? Reason,
    int? ToWarehouseId = null);
