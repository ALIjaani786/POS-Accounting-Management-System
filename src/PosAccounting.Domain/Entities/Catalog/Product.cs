using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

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
