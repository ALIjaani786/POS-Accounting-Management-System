using PosAccounting.Domain.Common;
using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class Unit : BaseEntity
{
    public string Name { get; set; } = "";
    public string ShortName { get; set; } = "";
    public bool AllowsFractions { get; set; }
}
