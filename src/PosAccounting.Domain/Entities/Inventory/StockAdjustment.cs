using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>Header for stock adjustments, transfers and damaged goods write-offs.</summary>
public class StockAdjustment : BaseEntity
{
    public string AdjustmentNumber { get; set; } = "";
    public DateOnly AdjustmentDate { get; set; }
    public StockMovementType Type { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    /// <summary>Destination for transfers.</summary>
    public int? ToWarehouseId { get; set; }
    public Warehouse? ToWarehouse { get; set; }
    public string? Reason { get; set; }
    public decimal TotalValue { get; set; }
    public int? JournalEntryId { get; set; }
    public JournalEntry? JournalEntry { get; set; }
    public ICollection<StockAdjustmentItem> Items { get; set; } = new List<StockAdjustmentItem>();
}
