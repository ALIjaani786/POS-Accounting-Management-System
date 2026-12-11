using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>Append-only ledger of every stock change. This is the source of truth for inventory history.</summary>
public class StockMovement
{
    public long Id { get; set; }
    public DateTime MovementDate { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public StockMovementType Type { get; set; }
    public decimal QuantityIn { get; set; }
    public decimal QuantityOut { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalCost { get; set; }
    /// <summary>Quantity on hand in this warehouse after the movement.</summary>
    public decimal BalanceQuantity { get; set; }
    /// <summary>Product weighted average cost after the movement.</summary>
    public decimal AverageCostAfter { get; set; }
    public string? Reference { get; set; }
    public JournalSourceType? SourceType { get; set; }
    public int? SourceId { get; set; }
    public string? Notes { get; set; }
    public string? CreatedBy { get; set; }
}
