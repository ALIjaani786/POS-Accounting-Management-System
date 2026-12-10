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

public record StockResult(decimal UnitCost, decimal QuantityAfter, decimal AverageCostAfter);

/// <summary>
/// Low-level stock engine used by sales, purchases and adjustments. It keeps the Inventory table,
/// the product's weighted average cost and the StockMovements ledger in step. It must run inside
/// the caller's database transaction and does not post journals itself.
/// </summary>
public interface IInventoryService
{
    /// <summary>Adds stock at <see cref="StockChange.UnitCost"/> and recalculates the weighted average cost.</summary>
    Task<StockResult> ReceiveAsync(StockChange change, CancellationToken ct = default);

    /// <summary>Removes stock at the current average cost (UnitCost is ignored) and returns the cost used.</summary>
    Task<StockResult> IssueAsync(StockChange change, CancellationToken ct = default);

    /// <summary>Removes stock at a specific cost (purchase returns) and recalculates the average for what remains.</summary>
    Task<StockResult> IssueAtCostAsync(StockChange change, CancellationToken ct = default);

    Task<decimal> QuantityOnHandAsync(int productId, int? warehouseId = null, CancellationToken ct = default);
}

public record AdjustmentLine(int ProductId, decimal Quantity, decimal? UnitCost = null);

public record StockAdjustmentRequest(
    DateOnly Date,
    StockMovementType Type,
    int WarehouseId,
    IReadOnlyList<AdjustmentLine> Lines,
    string? Reason,
    int? ToWarehouseId = null);

public interface IStockAdjustmentService
{
    /// <summary>
    /// Posts an adjustment in, adjustment out, damaged goods write-off, opening stock or transfer,
    /// with its accounting entry, in one transaction.
    /// </summary>
    Task<int> CreateAsync(StockAdjustmentRequest request, CancellationToken ct = default);
}
