using Domain.Authentication;
using Domain.Entitys.InstanceGroup.Dto;
using Domain.Entitys.Organization.Dto;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WebApi.Authorization;

/// <summary>
/// Чужой идентификатор организации не отдаёт карточку и не меняет запись.
/// Создание новой организации этот фильтр не закрывает: у неё ещё нет места в списке.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class RequireVisibleOrganizationAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var id = RecordId(context, static body => body is OrganizationView view ? view.Id : null);
        if (id.Length == 0)
        {
            await next();
            return;
        }

        var scope = await context.HttpContext.RequestServices
            .GetRequiredService<ICurrentVisibility>()
            .Current();
        if (!scope.AllowsOrganization(id))
        {
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
            return;
        }

        await next();
    }

    internal static string RecordId(ActionExecutingContext context, Func<object, string?> fromBody)
    {
        if (context.ActionArguments.TryGetValue("id", out var route) && route is string routeId)
        {
            var value = routeId.Trim();
            if (value.Length > 0)
                return value;
        }

        if (HttpMethods.IsPut(context.HttpContext.Request.Method)
            && context.ActionArguments.TryGetValue("data", out var body)
            && body is not null)
            return fromBody(body)?.Trim() ?? "";

        return "";
    }
}

/// <summary>
/// Чужой идентификатор группы не отдаёт и не меняет запись.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class RequireVisibleGroupAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var id = RequireVisibleOrganizationAttribute.RecordId(
            context,
            static body => body is InstanceGroupView view ? view.Id : null);
        if (id.Length == 0)
        {
            await next();
            return;
        }

        var scope = await context.HttpContext.RequestServices
            .GetRequiredService<ICurrentVisibility>()
            .Current();
        if (!scope.AllowsGroup(id))
        {
            context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
            return;
        }

        await next();
    }
}
