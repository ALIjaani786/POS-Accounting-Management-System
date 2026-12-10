namespace PosAccounting.Domain.Common;

/// <summary>Base type for every persisted entity. Audit columns are filled in by the DbContext.</summary>
public abstract class BaseEntity
{
    public int Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
