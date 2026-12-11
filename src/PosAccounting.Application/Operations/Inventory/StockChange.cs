using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

/// <summary>One stock change. Quantity is always positive; the type says the direction.</summary>
public record StockChange(
    int ProductId,
    int WarehouseId,
    decimal Quantity,
    decimal UnitCost,
    StockMovementType Type,
    DateTime Date,
    string? Reference = null,
    JournalSourceType? SourceType = null,
    int? SourceId = null,
    string? Notes = null);
