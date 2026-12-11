using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class Brand : BaseEntity
{
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
