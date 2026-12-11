using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>Single-row table with business-wide settings.</summary>
public class BusinessSettings
{
    public int Id { get; set; }
    public string BusinessName { get; set; } = "My Store";
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? TaxNumber { get; set; }
    public string CurrencyCode { get; set; } = "PKR";
    public string CurrencySymbol { get; set; } = "Rs";
    /// <summary>Default sales tax (GST) rate in percent.</summary>
    public decimal DefaultTaxRate { get; set; } = 18m;
    public bool PricesIncludeTax { get; set; }
    public string? ReceiptHeader { get; set; }
    public string? ReceiptFooter { get; set; } = "Thank you for shopping with us!";
    public string? LogoPath { get; set; }
    public bool RequireJournalApproval { get; set; } = true;
    public bool AllowNegativeStock { get; set; }
    public int FiscalYearStartMonth { get; set; } = 7;  // July, Pakistan's fiscal year
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
