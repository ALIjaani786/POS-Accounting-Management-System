using System.Security.Claims;
using PosAccounting.Application.Common;

namespace PosAccounting.Web.Infrastructure;

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _http;
    public CurrentUserService(IHttpContextAccessor http) => _http = http;

    public string? UserId => _http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
    public string? UserName => _http.HttpContext?.User.Identity?.IsAuthenticated == true ? _http.HttpContext.User.Identity.Name : null;
    public string? IpAddress => _http.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
