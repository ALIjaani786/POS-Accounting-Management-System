using System.Security.Claims;

namespace PosAccounting.Web.Infrastructure;

/// <summary>Looks up the permissions of the user's roles. Results are cached briefly and cleared when an admin edits a role.</summary>
public interface IPermissionService
{
    Task<bool> HasAsync(ClaimsPrincipal user, string permission);
    Task<HashSet<string>> GetForUserAsync(ClaimsPrincipal user);
    void Invalidate();
}
