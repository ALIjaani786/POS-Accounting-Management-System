using PosAccounting.Domain.Enums;

namespace PosAccounting.Application.Operations;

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
