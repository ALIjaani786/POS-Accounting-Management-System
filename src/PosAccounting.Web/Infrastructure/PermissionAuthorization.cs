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

public record PermissionRequirement(string Permission) : IAuthorizationRequirement;

/// <summary>Creates a policy on the fly for every "Permission:*" name, so no policy has to be registered by hand.</summary>
public class PermissionPolicyProvider : DefaultAuthorizationPolicyProvider
{
    public PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : base(options) { }

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(HasPermissionAttribute.Prefix, StringComparison.Ordinal))
            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(policyName[HasPermissionAttribute.Prefix.Length..]))
                .Build();
        return await base.GetPolicyAsync(policyName);
    }
}

/// <summary>Looks up the permissions of the user's roles. Results are cached briefly and cleared when an admin edits a role.</summary>
public interface IPermissionService
{
    Task<bool> HasAsync(ClaimsPrincipal user, string permission);
    Task<HashSet<string>> GetForUserAsync(ClaimsPrincipal user);
    void Invalidate();
}

public class PermissionService : IPermissionService
{
    private readonly AppDbContext _db;
    private readonly IMemoryCache _cache;
    private static CancellationTokenSource _reset = new();

    public PermissionService(AppDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<bool> HasAsync(ClaimsPrincipal user, string permission)
        => user.IsInRole(AppRoles.Administrator) || (await GetForUserAsync(user)).Contains(permission);

    public async Task<HashSet<string>> GetForUserAsync(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true) return new();
        if (user.IsInRole(AppRoles.Administrator)) return Permissions.All.Select(p => p.Code).ToHashSet();

        var roles = user.FindAll(ClaimTypes.Role).Select(c => c.Value).OrderBy(r => r).ToList();
        var key = "perms:" + string.Join("|", roles);
        return (await _cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            entry.AddExpirationToken(new Microsoft.Extensions.Primitives.CancellationChangeToken(_reset.Token));
            var codes = await (from rp in _db.RolePermissions
                               join r in _db.Roles on rp.RoleId equals r.Id
                               where roles.Contains(r.Name!)
                               select rp.Permission!.Code).Distinct().ToListAsync();
            return codes.ToHashSet();
        }))!;
    }

    public void Invalidate()
    {
        var old = Interlocked.Exchange(ref _reset, new CancellationTokenSource());
        old.Cancel();
        old.Dispose();
    }
}

public class PermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IPermissionService _permissions;
    public PermissionHandler(IPermissionService permissions) => _permissions = permissions;

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (await _permissions.HasAsync(context.User, requirement.Permission))
            context.Succeed(requirement);
    }
}
