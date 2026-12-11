using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>Gap-free document numbering, e.g. INV-000123. Rows are locked during allocation.</summary>
public class DocumentSequence
{
    public int Id { get; set; }
    public string Key { get; set; } = "";
    public string Prefix { get; set; } = "";
    public long NextNumber { get; set; } = 1;
    public int Padding { get; set; } = 6;
}
