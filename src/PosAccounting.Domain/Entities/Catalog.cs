using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class Category : BaseEntity
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public int? ParentId { get; set; }
    public Category? Parent { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Brand : BaseEntity
{
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public class Unit : BaseEntity
{
    public string Name { get; set; } = "";
    public string ShortName { get; set; } = "";
    public bool AllowsFractions { get; set; }
}

public class Warehouse : BaseEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Product : BaseEntity
{
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public string? Barcode { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    public int? BrandId { get; set; }
    public Brand? Brand { get; set; }
    public int UnitId { get; set; }
    public Unit? Unit { get; set; }
    /// <summary>Latest purchase price, for reference. Valuation uses <see cref="AverageCost"/>.</summary>
    public decimal PurchasePrice { get; set; }
    public decimal SellingPrice { get; set; }
    /// <summary>Weighted average cost, recalculated on every stock receipt.</summary>
    public decimal AverageCost { get; set; }
    /// <summary>Tax rate in percent. Null means use the business default rate.</summary>
    public decimal? TaxRate { get; set; }
    public decimal MinimumStockLevel { get; set; }
    public string? ImagePath { get; set; }
    public ProductStatus Status { get; set; } = ProductStatus.Active;
    public string? Description { get; set; }
    public ICollection<InventoryItem> Stock { get; set; } = new List<InventoryItem>();
}

/// <summary>Quantity on hand per product per warehouse. Always kept in step with the stock movement ledger.</summary>
public class InventoryItem
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public decimal Quantity { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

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
