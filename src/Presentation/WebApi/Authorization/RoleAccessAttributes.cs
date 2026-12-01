using Domain.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WebApi.Authorization;

/// <summary>
/// Закрывает действие, если роли не виден пункт меню.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireMenuAttribute : Attribute, IAuthorizationFilter
{
    private readonly string _menuId;

    public RequireMenuAttribute(string menuId) => _menuId = menuId;

    public void OnAuthorization(AuthorizationFilterContext context)
        => RoleAuthorization.Demand(context, RoleAccess.CanSee(UserRole.From(context.HttpContext.User), _menuId));
}

/// <summary>
/// Закрывает создание и изменение инстансов.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireInstanceChangeAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
        => RoleAuthorization.Demand(context, RoleAccess.CanChangeInstances(UserRole.From(context.HttpContext.User)));
}

/// <summary>
/// Закрывает создание и изменение организаций.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireOrganizationChangeAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
        => RoleAuthorization.Demand(context, RoleAccess.CanChangeOrganizations(UserRole.From(context.HttpContext.User)));
}

static class RoleAuthorization
{
    public static void Demand(AuthorizationFilterContext context, bool allowed)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated != true)
            return;

        if (context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
            return;

        if (!allowed)
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
    }
}
