using Microsoft.AspNetCore.Authorization;

namespace PosAccounting.Web.Infrastructure;

/// <summary>Protects a controller or action with a permission, e.g. [HasPermission(Permissions.UsersManage)].</summary>
public class HasPermissionAttribute : AuthorizeAttribute
{
    public const string Prefix = "Permission:";
    public HasPermissionAttribute(string permission) : base(Prefix + permission) { }
}
