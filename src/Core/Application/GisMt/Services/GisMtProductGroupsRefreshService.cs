using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Attributes;
using Domain.Entitys.Organization;
using Domain.Entitys.Organization.Interfaces;
using Domain.Entitys.SettingsSchema;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace Application.GisMt.Services;

/// <summary>
/// Запрашивает у True API открытые товарные группы организации и сохраняет их в карточку.
/// По таймеру не запускается: это делают фоновый цикл и ручной пункт «Получить товарные группы».
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtProductGroupsRefreshService(
    IGisMtTrueApiClient client,
    IApplicationState applicationState,
    IOrganizationRepository organizations,
    IGisMtRequestRepository requests)
{
    private const string NoToken = "Нет токена True API: товарные группы не запрошены";

    private const string NoGroups = "True API не вернул ни одной открытой товарной группы";

    public async Task<Result> Refresh(OrganizationEntity organization, CancellationToken cancellationToken = default)
    {
        var token = applicationState.TrueApiToken(organization.Inn).Token;
        if (string.IsNullOrWhiteSpace(token))
        {
            await Remember(organization, string.Empty, NoToken);
            return Result.Failure(NoToken);
        }

        var participants = await client.Participants(token, organization.Inn, cancellationToken);
        if (participants.IsFailure)
        {
            var error = GisMtHttpError.Text(participants.Error);

            // Тело ответа Честного знака идёт в журнал целиком, ошибка — коротким текстом.
            await Remember(organization, GisMtHttpError.Body(participants.Error), error);
            return Result.Failure(error);
        }

        var groups = participants.Value.Groups
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(TrueApiProductGroupCatalog.Resolve)
            .GroupBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        if (groups.Count == 0)
        {
            await Remember(organization, participants.Value.Json, NoGroups);
            return Result.Failure(NoGroups);
        }

        // Круг держит снимок начала: УПД и остатки этого круга должны увидеть свежие группы.
        organization.GisMtProductGroups = groups;

        // Карточка читается заново: участник запрашивался, пока с экрана её могли сохранить.
        var fresh = await organizations.GetById(organization.Id);
        if (fresh.IsFailure)
        {
            await Remember(organization, participants.Value.Json, fresh.Error);
            return Result.Failure(fresh.Error);
        }

        fresh.Value.GisMtProductGroups = groups;

        var saved = await organizations.Update(fresh.Value);
        if (saved.IsFailure)
        {
            await Remember(organization, participants.Value.Json, saved.Error);
            return Result.Failure(saved.Error);
        }

        await Remember(organization, participants.Value.Json, string.Empty);
        return Result.Success();
    }

    /// <summary>
    /// Журнал participants: успех хранит сырой ответ, отказ — ИНН, признак незавершения и текст.
    /// Токен True API в журнал не попадает.
    /// </summary>
    private async Task Remember(OrganizationEntity organization, string responseBody, string error) =>
        await requests.Add(GisMtRequestEntity.From(
            "participants",
            organization.Inn,
            organization.Inn,
            completed: string.IsNullOrEmpty(error),
            error: error,
            requestBody: organization.Inn,
            responseBody: responseBody,
            DateTimeOffset.UtcNow));
}
