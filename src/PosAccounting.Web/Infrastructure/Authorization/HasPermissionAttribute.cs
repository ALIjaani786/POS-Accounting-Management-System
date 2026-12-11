using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using PosAccounting.Application.Security;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Web.Infrastructure;

/// <summary>Protects a controller or action with a permission, e.g. [HasPermission(Permissions.UsersManage)].</summary>
public class HasPermissionAttribute : AuthorizeAttribute
{
    public const string Prefix = "Permission:";
    public HasPermissionAttribute(string permission) : base(Prefix + permission) { }
}
