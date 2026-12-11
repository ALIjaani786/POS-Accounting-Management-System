using Microsoft.AspNetCore.Authorization;

namespace PosAccounting.Web.Infrastructure;

public record PermissionRequirement(string Permission) : IAuthorizationRequirement;
