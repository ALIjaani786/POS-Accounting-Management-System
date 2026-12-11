using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>
/// A customer. The outstanding balance is not stored: it is the sum of posted Accounts Receivable
/// lines tagged with this customer, so it always reconciles to the control account.
/// </summary>
public class Customer : BaseEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? TaxNumber { get; set; }
    public decimal CreditLimit { get; set; }
    public bool IsWalkIn { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
}
