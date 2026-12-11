using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace PosAccounting.Web.Infrastructure;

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
