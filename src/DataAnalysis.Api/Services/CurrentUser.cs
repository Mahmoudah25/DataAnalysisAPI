using System.Security.Claims;
using DataAnalysis.Application.Abstractions;

namespace DataAnalysis.Api.Services;

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public bool IsAdmin => Principal?.IsInRole("Admin") ?? false;
}
