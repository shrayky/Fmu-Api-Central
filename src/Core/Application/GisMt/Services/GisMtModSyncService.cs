using System.Text.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Attributes;
using Domain.Entitys.Organization;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Application.GisMt.Services;

/// <summary>
/// Добавляет в Честный знак МОД по товарным группам организации: ФИАС берётся из торговых точек.
/// По таймеру не запускается — только кнопка «Синхронизировать МОД».
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtModSyncService(
    ICrptManufactureClient client,
    IApplicationState applicationState,
    IGisMtRequestRepository requests,
    ILogger<GisMtModSyncService> logger)
{
    private const int MaxPages = 50;

    private const string NoToken = "Нет токена True API";

    private const string NoGroups = "Нет товарных групп";

    private const string NoFias = "Нет торговых точек с ФИАС";

    private readonly ICrptManufactureClient _client = client;
    private readonly IApplicationState _applicationState = applicationState;
    private readonly IGisMtRequestRepository _requests = requests;
    private readonly ILogger<GisMtModSyncService> _logger = logger;

    public async Task<Result<GisMtModSyncReport>> Sync(
        OrganizationEntity organization,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var token = _applicationState.TrueApiToken(organization.Inn).Token;
            if (string.IsNullOrWhiteSpace(token))
                return await Refuse(organization, NoToken);

            var groups = GroupIds(organization);
            if (groups.Count == 0)
                return await Refuse(organization, NoGroups);

            var fiasIds = FiasIds(organization);
            if (fiasIds.Count == 0)
                return await Refuse(organization, NoFias);

            var report = new GisMtModSyncReport();
            foreach (var groupId in groups)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var known = await LoadKnown(organization, token, groupId, cancellationToken);
                if (known.IsFailure)
                {
                    report.Errors.Add($"Группа {groupId}: {known.Error}");
                    continue;
                }

                foreach (var fiasId in fiasIds)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (known.Value.Contains(fiasId))
                    {
                        report.Skipped++;
                        continue;
                    }

                    var parameters = $"productGroupId={groupId}; fiasId={fiasId}";
                    var address = await Tracked(
                        organization,
                        "address/fias",
                        parameters,
                        string.Empty,
                        () => _client.Address(token, fiasId, cancellationToken));
                    if (address.IsFailure)
                    {
                        report.Errors.Add($"Группа {groupId}, ФИАС {fiasId}: {address.Error}");
                        continue;
                    }

                    var added = await Tracked(
                        organization,
                        "manufacture/add",
                        parameters,
                        AddBody(groupId, fiasId),
                        () => _client.Add(token, groupId, fiasId, cancellationToken));
                    if (added.IsFailure)
                    {
                        report.Errors.Add($"Группа {groupId}, ФИАС {fiasId}: {added.Error}");
                        continue;
                    }

                    report.Added++;
                }
            }

            return Result.Success(report);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка синхронизации МОД для {Inn}", organization.Inn);
            return Result.Failure<GisMtModSyncReport>(ex.Message);
        }
    }

    /// <summary>
    /// Сайт отдаёт список страницами. Пока last не true, номер страницы растёт с нуля.
    /// Потолок страниц не даёт крутиться, если признак last так и не пришёл.
    /// </summary>
    private async Task<Result<HashSet<string>>> LoadKnown(
        OrganizationEntity organization,
        string token,
        int groupId,
        CancellationToken cancellationToken)
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var page = 0; page < MaxPages; page++)
        {
            var parameters = page == 0
                ? $"productGroupId={groupId}"
                : $"productGroupId={groupId}; page={page}";
            var listed = await Tracked(
                organization,
                "manufacture/search",
                parameters,
                string.Empty,
                () => _client.Search(token, groupId, page, cancellationToken));
            if (listed.IsFailure)
                return Result.Failure<HashSet<string>>(listed.Error);

            var parsed = Parse(listed.Value);
            if (parsed.IsFailure)
                return Result.Failure<HashSet<string>>(parsed.Error);

            foreach (var fiasId in parsed.Value.FiasIds)
                known.Add(fiasId);

            if (parsed.Value.Last)
                return Result.Success(known);
        }

        return Result.Failure<HashSet<string>>("список МОД не закончился");
    }

    private async Task<Result<GisMtModSyncReport>> Refuse(OrganizationEntity organization, string error)
    {
        var saved = await _requests.Add(GisMtRequestEntity.From(
            "mods",
            organization.Inn,
            organization.Inn,
            completed: false,
            error: error,
            requestBody: string.Empty,
            responseBody: string.Empty,
            DateTimeOffset.UtcNow));
        if (saved.IsFailure)
            _logger.LogWarning("Журнал ГИС МТ: {Error}", saved.Error);

        return Result.Failure<GisMtModSyncReport>(error);
    }

    private async Task<Result<string>> Tracked(
        OrganizationEntity organization,
        string method,
        string parameters,
        string requestBody,
        Func<Task<Result<string>>> call)
    {
        var result = await call();
        var saved = await _requests.Add(GisMtRequestEntity.From(
            method,
            parameters,
            organization.Inn,
            result.IsSuccess,
            result.IsFailure ? GisMtHttpError.Text(result.Error) : string.Empty,
            requestBody,
            result.IsSuccess ? result.Value : GisMtHttpError.Body(result.Error),
            DateTimeOffset.UtcNow));
        if (saved.IsFailure)
            _logger.LogWarning("Журнал ГИС МТ: {Error}", saved.Error);

        return result.IsFailure
            ? Result.Failure<string>(GisMtHttpError.Text(result.Error))
            : result;
    }

    private static List<int> GroupIds(OrganizationEntity organization) =>
        (organization.GisMtProductGroups ?? [])
            .Select(group => group.Code)
            .Where(code => code > 0)
            .Distinct()
            .ToList();

    private static List<string> FiasIds(OrganizationEntity organization) =>
        (organization.SalePoints ?? [])
            .Where(point => !point.Closed)
            .Select(point => (point.FiasId ?? "").Trim())
            .Where(fias => fias.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Удалённый МОД в список не входит: тот же ФИАС можно добавить снова.
    /// Нет признака last — страница последняя, иначе при обрыве ответа пойдут лишние запросы.
    /// </summary>
    private static Result<ManufacturePage> Parse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            var root = document.RootElement;
            var last = !root.TryGetProperty("last", out var lastElement) || lastElement.ValueKind != JsonValueKind.False;
            var fiasIds = new List<string>();
            if (root.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in result.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                        continue;

                    if (item.TryGetProperty("isDeleted", out var deleted) && deleted.ValueKind == JsonValueKind.True)
                        continue;

                    if (!item.TryGetProperty("fiasId", out var fias) || fias.ValueKind != JsonValueKind.String)
                        continue;

                    var value = (fias.GetString() ?? "").Trim();
                    if (value.Length > 0)
                        fiasIds.Add(value);
                }
            }

            return Result.Success(new ManufacturePage(last, fiasIds));
        }
        catch (JsonException)
        {
            return Result.Failure<ManufacturePage>("список МОД не разобран");
        }
    }

    private static string AddBody(int productGroupId, string fiasId) =>
        JsonSerializer.Serialize(new AddPayload(productGroupId, fiasId));

    private sealed record ManufacturePage(bool Last, List<string> FiasIds);

    private sealed record AddPayload(
        [property: JsonPropertyName("productGroupId")] int ProductGroupId,
        [property: JsonPropertyName("fiasId")] string FiasId);
}
