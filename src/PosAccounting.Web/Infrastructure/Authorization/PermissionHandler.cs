using Microsoft.AspNetCore.Authorization;

namespace PosAccounting.Web.Infrastructure;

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
