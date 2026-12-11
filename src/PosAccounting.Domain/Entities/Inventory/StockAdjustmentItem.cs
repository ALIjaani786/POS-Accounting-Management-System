using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class StockAdjustmentItem
{
    public int Id { get; set; }
    public int StockAdjustmentId { get; set; }
    public StockAdjustment? StockAdjustment { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalCost { get; set; }
}
