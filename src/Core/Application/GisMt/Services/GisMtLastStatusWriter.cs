using CSharpFunctionalExtensions;
using Domain.Attributes;
using Domain.Entitys.Organization.Interfaces;
using Domain.GisMt.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Application.GisMt.Services;

/// <summary>
/// Пишет последнюю строку фонового прохода в карточку организации.
/// Карточка читается заново: круг идёт минутами, и сохранённые с экрана поля нельзя затирать снимком его начала.
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtLastStatusWriter(IOrganizationRepository organizations)
{
    private readonly IOrganizationRepository _organizations = organizations;

    public async Task<Result> Write(string organizationId, GisMtLastStatus status)
    {
        var fresh = await _organizations.GetById(organizationId);
        if (fresh.IsFailure)
            return Result.Failure(fresh.Error);

        fresh.Value.GisMtLastStatus = status;
        return await _organizations.Update(fresh.Value);
    }
}
