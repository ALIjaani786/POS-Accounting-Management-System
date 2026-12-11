using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using PosAccounting.Application.Security;
using PosAccounting.Infrastructure.Persistence;

namespace PosAccounting.Web.Infrastructure;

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
