using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Web.Models;

public class ProductListItem
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public string? Barcode { get; set; }
    public string Category { get; set; } = "";
    public string? Brand { get; set; }
    public string Unit { get; set; } = "";
    public decimal SellingPrice { get; set; }
    public decimal AverageCost { get; set; }
    public decimal Quantity { get; set; }
    public decimal MinimumStockLevel { get; set; }
    public ProductStatus Status { get; set; }
    public string? ImagePath { get; set; }
}

public class ProductEditViewModel
{
    public int? Id { get; set; }
    [Required, StringLength(200), Display(Name = "Product name")] public string Name { get; set; } = "";
    [Required, StringLength(50), Display(Name = "SKU")] public string Sku { get; set; } = "";
    [StringLength(50)] public string? Barcode { get; set; }
    [Required, Display(Name = "Category")] public int? CategoryId { get; set; }
    [Display(Name = "Brand")] public int? BrandId { get; set; }
    [Required, Display(Name = "Unit")] public int? UnitId { get; set; }
    [Range(0, 999999999), Display(Name = "Purchase price")] public decimal PurchasePrice { get; set; }
    [Range(0, 999999999), Display(Name = "Selling price")] public decimal SellingPrice { get; set; }
    [Range(0, 100), Display(Name = "Tax rate % (blank = default)")] public decimal? TaxRate { get; set; }
    [Range(0, 999999999), Display(Name = "Minimum stock level")] public decimal MinimumStockLevel { get; set; }
    public ProductStatus Status { get; set; } = ProductStatus.Active;
    [StringLength(1000)] public string? Description { get; set; }
    public string? ImagePath { get; set; }
    [Display(Name = "Product image")] public IFormFile? Image { get; set; }
    [Display(Name = "Remove image")] public bool RemoveImage { get; set; }

    // Opening stock, only when creating a product
    [Range(0, 999999999), Display(Name = "Opening quantity")] public decimal OpeningQuantity { get; set; }
    [Range(0, 999999999), Display(Name = "Opening unit cost")] public decimal? OpeningUnitCost { get; set; }

    public decimal AverageCost { get; set; }
    public List<SelectListItem> Categories { get; set; } = new();
    public List<SelectListItem> Brands { get; set; } = new();
    public List<SelectListItem> Units { get; set; } = new();
}

public class SimpleItemViewModel
{
    public int? Id { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = "";
    [StringLength(20)] public string? Code { get; set; }
    [StringLength(300)] public string? Extra { get; set; }
    public int? ParentId { get; set; }
    public bool Flag { get; set; }
    public bool IsActive { get; set; } = true;
}
