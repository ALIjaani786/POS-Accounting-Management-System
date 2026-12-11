using PosAccounting.Domain.Common;

namespace PosAccounting.Domain.Entities;

public class Unit : BaseEntity
{
    public string Name { get; set; } = "";
    public string ShortName { get; set; } = "";
    public bool AllowsFractions { get; set; }
}
