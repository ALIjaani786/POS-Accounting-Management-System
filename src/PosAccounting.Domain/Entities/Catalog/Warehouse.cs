using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class Warehouse : BaseEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}
