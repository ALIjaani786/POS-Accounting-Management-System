using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>A supplier. The payable balance comes from posted Accounts Payable lines tagged with this supplier.</summary>
public class Supplier : BaseEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? TaxNumber { get; set; }
    public int PaymentTermsDays { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
}
