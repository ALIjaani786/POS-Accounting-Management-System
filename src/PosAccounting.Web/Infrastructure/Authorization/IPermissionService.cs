using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using PosAccounting.Application.Security;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Web.Infrastructure;

/// <summary>Looks up the permissions of the user's roles. Results are cached briefly and cleared when an admin edits a role.</summary>
public interface IPermissionService
{
    Task<bool> HasAsync(ClaimsPrincipal user, string permission);
    Task<HashSet<string>> GetForUserAsync(ClaimsPrincipal user);
    void Invalidate();
}
