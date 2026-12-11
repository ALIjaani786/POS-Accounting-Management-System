using PosAccounting.Domain.Enums;

namespace PosAccounting.Domain.Entities;

public class RolePermission
{
    public string RoleId { get; set; } = "";
    public int PermissionId { get; set; }
    public Permission? Permission { get; set; }
}
