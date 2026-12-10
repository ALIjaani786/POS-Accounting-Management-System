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

/// <summary>Gap-free document numbering, e.g. INV-000123. Rows are locked during allocation.</summary>
public class DocumentSequence
{
    public int Id { get; set; }
    public string Key { get; set; } = "";
    public string Prefix { get; set; } = "";
    public long NextNumber { get; set; } = 1;
    public int Padding { get; set; } = 6;
}

/// <summary>A single grantable permission, e.g. "Accounts.Manage".</summary>
public class Permission
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Module { get; set; } = "";
    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}

public class RolePermission
{
    public string RoleId { get; set; } = "";
    public int PermissionId { get; set; }
    public Permission? Permission { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; }
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public AuditAction Action { get; set; }
    public string EntityName { get; set; } = "";
    public string? EntityId { get; set; }
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public string? IpAddress { get; set; }
}
