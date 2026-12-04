using System.Security.Claims;
using Domain.Authentication;
using Domain.Entitys.Users.Interfaces;

namespace WebApi.Authorization;

/// <summary>
/// Берёт списки из базы по логину токена. Агент, фоновая работа и вход без базы не ограничиваются.
/// </summary>
public sealed class HttpCurrentVisibility : ICurrentVisibility
{
    private readonly IHttpContextAccessor _http;
    private readonly IUserRepository _users;

    public HttpCurrentVisibility(IHttpContextAccessor http, IUserRepository users)
    {
        _http = http;
        _users = users;
    }

    public async Task<VisibilityScope> Current()
    {
        var principal = _http.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true || !UserAuthPolicy.IsUser(principal))
            return VisibilityScope.Unrestricted;

        var login = principal.Identity?.Name;
        if (string.IsNullOrWhiteSpace(login))
            login = principal.FindFirst(ClaimTypes.Name)?.Value;
        if (string.IsNullOrWhiteSpace(login))
            return VisibilityScope.Unrestricted;

        var user = await _users.ByName(login);
        if (user.IsFailure)
            return VisibilityScope.Unrestricted;

        return VisibilityScope.From(user.Value.OrganizationIds, user.Value.InstanceGroupIds);
    }
}
