using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class PurchaseItem
{
    public int Id { get; set; }
    public int PurchaseId { get; set; }
    public Purchase? Purchase { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    /// <summary>Unit cost after invoice discount and shipping are spread over the lines. This is what enters inventory.</summary>
    public decimal LandedUnitCost { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
}
