using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

/// <summary>A single grantable permission, e.g. "Accounts.Manage".</summary>
public class Permission
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Module { get; set; } = "";
    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}
