using Application.SoftwareUpdates.Interfaces;
using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Authentication;
using Domain.Attributes;
using Domain.Configuration.Interfaces;
using Domain.Configuration.Options;
using Domain.Dto.FmuApiExchangeData;
using Domain.Dto.FmuApiExchangeData.Answer;
using Domain.Dto.FmuApiExchangeData.DataPacket;
using Domain.Dto.FmuApiExchangeData.DataPacket.FmuApiState;
using Domain.Dto.FmuApiExchangeData.Request;
using Domain.Dto.Responces;
using Domain.Entitys.Instance;
using Domain.Entitys.Instance.Dto;
using Domain.Entitys.Instance.Interfaces;
using Domain.Entitys.InstanceGroup;
using Domain.Entitys.InstanceGroup.Dto;
using Domain.Entitys.Interfaces;
using Application.SettingsSchema;
using Domain.Entitys.SettingsSchema;
using Domain.Entitys.SettingsSchema.Interfaces;
using Domain.Entitys.SoftwareUpdateFiles;
using Domain.Entitys.MarkCheckStatistics.Interfaces;
using Domain.Entitys.MarksCheckStatistic;
using Domain.Entitys.Organization.Interfaces;
using Domain.TrueApiIntegration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shared.Json;
using Shared.Strings;
using System.Text.Json;

namespace Application.Instance.Services;

[AutoRegisterService()]
public class InstanceManagerService : IInstanceManagerService
{
    private readonly ILogger<IInstanceManagerService> _logger;
    private readonly IInstanceRepository _instanceRepository;
    private readonly IInstanceGroupRepository _instanceGroupRepository;
    private readonly ISettingsSchemaRepository _settingsSchemaRepository;
    private readonly Lazy<ISoftwareUpdatesManagerService> _softwareVersionsManager;
    private readonly IMarksCheckStatisticRepository _marksCheckStatisticRepository;
    private readonly IParametersService _parametersService;
    private readonly IOrganizationRepository _organizationRepository;
    private readonly IApplicationState _applicationState;
    private readonly ICurrentVisibility _visibility;

    public InstanceManagerService(ILogger<IInstanceManagerService> logger, IInstanceRepository instanceRepository,
        IInstanceGroupRepository instanceGroupRepository,
        ISettingsSchemaRepository settingsSchemaRepository,
        IServiceProvider serviceProvider, IMarksCheckStatisticRepository marksCheckStatisticRepository,
        IParametersService parametersService,
        IOrganizationRepository organizationRepository,
        IApplicationState applicationState,
        ICurrentVisibility? visibility = null)
    {
        _logger = logger;
        _instanceRepository = instanceRepository;
        _instanceGroupRepository = instanceGroupRepository;
        _settingsSchemaRepository = settingsSchemaRepository;
        
        _softwareVersionsManager =
            new Lazy<ISoftwareUpdatesManagerService>(serviceProvider
                .GetRequiredService<ISoftwareUpdatesManagerService>);

        _marksCheckStatisticRepository = marksCheckStatisticRepository;
        _parametersService = parametersService;
        _organizationRepository = organizationRepository;
        _applicationState = applicationState;
        _visibility = visibility ?? UnrestrictedVisibility.Instance;
    }

    public async Task<Result<FmuApiCentralResponse>> UpdateFmuApiInstanceInformation(string instanceData, bool markLegacyAccess = false)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(instanceData));
        var packet = await JsonSerializer.DeserializeAsync<DataPacket>(stream);

        if (packet == null)
            return Result.Failure<FmuApiCentralResponse>("Не удалось преобразовать входящий пакет");

        var entitySearchResult = await _instanceRepository.ByToken(packet.Token);

        if (entitySearchResult.IsFailure)
            return Result.Failure<FmuApiCentralResponse>(entitySearchResult.Error);

        var instanceEntity = entitySearchResult.Value;

        var encodedData = packet.Data;

        if (!string.IsNullOrEmpty(instanceEntity.SecretKey))
        {
            encodedData = SecretString.DecryptData(packet.Data, instanceEntity.SecretKey);
        }

        using var payload = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(encodedData));

        Payload? fmuApiState;

        try
        {
            fmuApiState = await JsonSerializer.DeserializeAsync<Payload>(payload);
        }
        catch (Exception e)
        {
            return Result.Failure<FmuApiCentralResponse>(
                $"Входящий пакет не соответствует ожидаемой структуре! {e.Message}");
        }

        if (fmuApiState == null)
            return Result.Failure<FmuApiCentralResponse>(
                "Входящий пакет не соответствует ожидаемой структуре!");

        instanceEntity.UpdatedAt = DateTime.Now;

        if (markLegacyAccess)
            instanceEntity.LastLegacyAccessUtc = DateTime.UtcNow;

        instanceEntity.Cdn = fmuApiState.CdnInformation;
        instanceEntity.LocalModules = fmuApiState.LocalModuleInformation;
        instanceEntity.TsPiots = fmuApiState.TsPiotsInforamtion;
        instanceEntity.NodeInformation = fmuApiState.NodeInformation;

        var loadStatisticResult = await UpdateNodeStatistics(instanceEntity, fmuApiState.CheckMarkStatisticInformation);

        if (loadStatisticResult.IsFailure)
            return Result.Failure<FmuApiCentralResponse>(loadStatisticResult.Error);

        instanceEntity.Settings = await ResolveSettingsForSave(instanceEntity, fmuApiState.FmuApiSetting);

        var updateResult = await _instanceRepository.Update(instanceEntity);

        var (needUpdate, updateHash) = await ResolveAvailableUpdate(instanceEntity, fmuApiState.FmuApiSetting);

        var softwareUpdateSettings = (await _parametersService.Current()).SoftwareUpdateSettings;
        var schedule = await ResolveUpdateSchedule(instanceEntity, softwareUpdateSettings);

        if (needUpdate && !schedule.IsAllowedNow())
        {
            _logger.LogInformation(
                "Обновление для узла {Token} скрыто: текущее время вне разрешённых интервалов загрузки",
                instanceEntity.Id);
            needUpdate = false;
            updateHash = string.Empty;
        }

        var organizations = await _organizationRepository.All();
        var allowedOrganizationIds = await OrganizationIdsForInstance(instanceEntity);
        var answer = new FmuApiCentralResponse()
        {
            SettingsUpdateAvailable = instanceEntity.SettingsModified,
            SoftwareUpdateAvailable = needUpdate,
            UpdateHash = updateHash,
            Success = true,
            CentralServerProperties = CreateCentralServerProperties(softwareUpdateSettings, schedule),
            TrueApiTokens = TrueApiExchangeTokens.ForExchange(
                organizations,
                _applicationState.TrueApiTokens(),
                allowedOrganizationIds),
            XApiKeys = XApiKeyExchange.ForExchange(
                organizations,
                _applicationState.XApiKeys(),
                allowedOrganizationIds,
                DateTime.Now),
        };

        return updateResult.IsSuccess
            ? Result.Success(answer)
            : Result.Failure<FmuApiCentralResponse>(updateResult.Error);
    }

    private async Task<Result> UpdateNodeStatistics(InstanceEntity instanceEntity, List<CheckMarkStatisticInformation> checkMarkStatistics)
    {
        var statisticsEntity = new List<MarkCheckStatisticsEntity>();

        foreach (var statistic in checkMarkStatistics)
        {
            MarkCheckStatisticsEntity checkStatisticsEntity = new()
            {
                NodeId = instanceEntity.Id,
                Date = statistic.Date,
                Total = statistic.MarkCheckStatistics.Total,
                SuccessfulOnlineChecks = statistic.MarkCheckStatistics.SuccessfulOnlineChecks,
                SuccessfulOfflineChecks = statistic.MarkCheckStatistics.SuccessfulOfflineChecks,
                Id = $"{instanceEntity.Id}_{statistic.Date}",
            };

            statisticsEntity.Add(checkStatisticsEntity);
        }

        return await _marksCheckStatisticRepository.AddRange(statisticsEntity);
    }

    public async Task<PaginatedResponse<InstanceMonitoringInformation>> InstancesList(
        int pageNumber,
        int pageSize,
        InstanceListFilter filter)
    {
        filter = NormalizeFilter(filter);
        var scope = await _visibility.Current();
        var answer = scope.AllGroups
            ? await _instanceRepository.List(pageNumber, pageSize, filter)
            : await ListedByGroups(pageNumber, pageSize, filter, scope);

        if (answer.IsFailure)
        {
            return new PaginatedResponse<InstanceMonitoringInformation>()
            {
                ListEnabled = false,
                Description = answer.Error,
                Content = [],
                CurrentPage = 1,
                PageSize = pageSize,
                TotalCount = 0,
            };
        }

        var groupNames = await ResolveGroupNames(answer.Value.Content.Select(entity => entity.GroupId));
        List<InstanceMonitoringInformation> content = [];

        foreach (var entity in answer.Value.Content)
        {
            InstanceMonitoringInformation record = new()
            {
                Name = entity.Name,
                Token = entity.Id,
                Version = $"{entity.Settings.Version}.{entity.Settings.Assembly} {entity.NodeInformation.Architecture} {entity.NodeInformation.Os}",
                LastUpdated = entity.UpdatedAt,
                LocalModules = entity.LocalModules,
                TsPiots = entity.TsPiots,
                Address = entity.Address,
                ForcedUpdateId = entity.ForcedUpdateId,
                Group = new GroupLink
                {
                    Id = entity.GroupId,
                    Name = groupNames.GetValueOrDefault(entity.GroupId, string.Empty)
                },
                SettingsModified = entity.SettingsModified
            };

            content.Add(record);
        }

        return new()
        {
            Content = content,
            CurrentPage = answer.Value.CurrentPage,
            PageSize = answer.Value.PageSize,
            TotalCount = answer.Value.TotalCount,
            ListEnabled = answer.Value.ListEnabled,
            Description = answer.Value.Description,
        };
    }

    public async Task<bool> CreateNew(InstanceMonitoringInformation instance)
    {
        var scope = await _visibility.Current();
        if (!scope.AllowsGroup(instance.Group?.Id))
            return false;

        var existInstance = await _instanceRepository.ByToken(instance.Token);
        if (existInstance.IsSuccess && !scope.AllowsGroup(existInstance.Value.GroupId))
            return false;

        InstanceEntity entity = new()
        {
            Id = instance.Token,
            Name = instance.Name,
            CreatedAt = DateTime.Now,
            UpdatedAt = instance.LastUpdated,
            SecretKey = instance.SecretKey,
            Address = instance.Address,
            GroupId = instance.Group?.Id ?? string.Empty,
            SettingsModified = existInstance.IsSuccess && instance.SettingsModified
        };

        if (existInstance.IsSuccess)
        {
            entity.LocalModules = existInstance.Value.LocalModules;
            entity.NodeInformation = existInstance.Value.NodeInformation;
            entity.Settings = existInstance.Value.Settings;
            entity.Cdn = existInstance.Value.Cdn;
            entity.TsPiots = existInstance.Value.TsPiots;
            entity.ForcedUpdateId = existInstance.Value.ForcedUpdateId;
        }
        else if (entity.SettingsModified)
        {
            entity.Settings = await ApplyGroupSchema(entity.GroupId, entity.Settings);
        }

        var createResult = await _instanceRepository.CreateInstance(entity);

        return createResult.IsSuccess;
    }

    public async Task<Result> Delete(string token)
    {
        var entitySearch = await _instanceRepository.ByToken(token);
        if (entitySearch.IsSuccess && !await CanSee(entitySearch.Value))
            return Result.Failure(RoleAccess.Denied);

        var nodeId = entitySearch.IsSuccess ? entitySearch.Value.Id : token;

        var statsResult = await _marksCheckStatisticRepository.DeleteByNodeId(nodeId);
        if (statsResult.IsFailure)
            return statsResult;

        if (entitySearch.IsFailure)
            return Result.Success();

        var deleteResult = await _instanceRepository.DeleteInstance(entitySearch.Value);
        return deleteResult.IsSuccess
            ? Result.Success()
            : Result.Failure(deleteResult.Error);
    }

    public async Task<string> InstanceSettings(string token)
    {
        var entitySearch = await _instanceRepository.ByToken(token);

        if (entitySearch.IsFailure || !await CanSee(entitySearch.Value))
            return string.Empty;

        var settings = await JsonHelpers.SerializeAsync(entitySearch.Value.Settings);

        if (!string.IsNullOrEmpty(entitySearch.Value.SecretKey))
        {
            settings = SecretString.EncryptData(settings, entitySearch.Value.SecretKey);
        }

        return settings;
    }

    public async Task MarkLegacyAccess(string token)
    {
        var entitySearch = await _instanceRepository.ByToken(token);
        if (entitySearch.IsFailure || !await CanSee(entitySearch.Value))
            return;

        entitySearch.Value.LastLegacyAccessUtc = DateTime.UtcNow;
        await _instanceRepository.Update(entitySearch.Value);
    }

    public async Task<Result> SettingsUploaded(string token)
    {
        var entitySearch = await _instanceRepository.ByToken(token);

        if (entitySearch.IsFailure)
            return Result.Failure($"Узел с id {token} не найден");

        if (!await CanSee(entitySearch.Value))
            return Result.Failure(RoleAccess.Denied);

        entitySearch.Value.SettingsModified = false;

        var updateResult = await _instanceRepository.Update(entitySearch.Value);

        return updateResult.IsSuccess ? Result.Success() : Result.Failure(updateResult.Error);
    }

    public async Task<Result<SoftwareUpdateFileDownload>> FmuApiUpdate(string token, long? rangeFrom)
    {
        var entitySearch = await _instanceRepository.ByToken(token);

        if (entitySearch.IsFailure)
            return Result.Failure<SoftwareUpdateFileDownload>(entitySearch.Error);

        if (!await CanSee(entitySearch.Value))
            return Result.Failure<SoftwareUpdateFileDownload>(RoleAccess.Denied);

        var entity = entitySearch.Value;

        var softwareUpdateSettings = (await _parametersService.Current()).SoftwareUpdateSettings;
        var schedule = await ResolveUpdateSchedule(entity, softwareUpdateSettings);

        if (!schedule.IsAllowedNow())
            return Result.Failure<SoftwareUpdateFileDownload>("Загрузка обновления недоступна вне разрешённых интервалов");

        Result<SoftwareUpdateFileDownload> download;

        if (!string.IsNullOrWhiteSpace(entity.ForcedUpdateId))
        {
            download = await _softwareVersionsManager.Value.FmuApiUpdateById(entity.ForcedUpdateId, rangeFrom);

            if (download.IsFailure)
            {
                entity.ForcedUpdateId = string.Empty;
                await _instanceRepository.Update(entity);
            }
            else
            {
                await ClearForcedUpdateIfDownloadCompleted(entity, download.Value);
                return download;
            }
        }

        if (!await AutoUpdateAllowed(entity))
            return Result.Failure<SoftwareUpdateFileDownload>("Автообновление запрещено группой инстанса");

        var (needUpdate, _) = await _softwareVersionsManager.Value.NeedUpdate(entity.NodeInformation.Os,
            entity.NodeInformation.Architecture,
            entity.Settings.Version,
            entity.Settings.Assembly);

        if (!needUpdate)
            return Result.Failure<SoftwareUpdateFileDownload>($"Для узла с id {token} не требуется обновление");

        return await _softwareVersionsManager.Value.FmuApiUpdateData(
            entity.NodeInformation.Os,
            entity.NodeInformation.Architecture,
            entity.Settings.Version,
            entity.Settings.Assembly,
            rangeFrom);
    }

    public async Task<Result<ForceUpdateResult>> AssignForcedUpdate(IReadOnlyList<string> tokens, string updateId)
    {
        try
        {
            if (tokens == null || tokens.Count == 0)
                return Result.Failure<ForceUpdateResult>("Не выбраны инстансы");

            if (string.IsNullOrWhiteSpace(updateId))
                return Result.Failure<ForceUpdateResult>("Не указан идентификатор обновления");

            var updateSearch = await _softwareVersionsManager.Value.ById(updateId);
            if (updateSearch.IsFailure)
                return Result.Failure<ForceUpdateResult>(updateSearch.Error);

            var update = updateSearch.Value;
            var assigned = 0;
            var skipped = 0;

            foreach (var token in tokens.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var instanceSearch = await _instanceRepository.ByToken(token);
                if (instanceSearch.IsFailure
                    || !await CanSee(instanceSearch.Value)
                    || !OsArchMatches(instanceSearch.Value.NodeInformation, update))
                {
                    skipped++;
                    continue;
                }

                var instance = instanceSearch.Value;
                instance.ForcedUpdateId = update.Id;
                var save = await _instanceRepository.Update(instance);
                if (save.IsFailure)
                {
                    skipped++;
                    continue;
                }

                assigned++;
            }

            return Result.Success(new ForceUpdateResult
            {
                Assigned = assigned,
                Skipped = skipped,
                Description = $"Назначено: {assigned}, пропущено: {skipped}"
            });
        }
        catch (Exception ex)
        {
            return Result.Failure<ForceUpdateResult>(ex.Message);
        }
    }

    /// <summary>
    /// Назначает инстансам группу и готовит настройки группы к выгрузке.
    /// Пустая группа снимает привязку, настройки не меняются.
    /// </summary>
    public async Task<Result<GroupAssignResult>> AssignGroup(IReadOnlyList<string> tokens, string groupId)
    {
        try
        {
            if (tokens == null || tokens.Count == 0)
                return Result.Failure<GroupAssignResult>("Не выбраны инстансы");

            var targetGroupId = groupId?.Trim() ?? string.Empty;
            var scope = await _visibility.Current();
            if (!scope.AllowsGroup(targetGroupId) && !string.IsNullOrEmpty(targetGroupId))
                return Result.Failure<GroupAssignResult>(RoleAccess.Denied);

            InstanceGroupEntity? group = null;

            if (!string.IsNullOrEmpty(targetGroupId))
            {
                var groupSearch = await _instanceGroupRepository.GetById(targetGroupId);
                if (groupSearch.IsFailure)
                    return Result.Failure<GroupAssignResult>(groupSearch.Error);

                group = groupSearch.Value;
            }

            var assigned = 0;
            var skipped = 0;

            foreach (var token in tokens.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var instanceSearch = await _instanceRepository.ByToken(token);
                if (instanceSearch.IsFailure || !scope.AllowsGroup(instanceSearch.Value.GroupId))
                {
                    skipped++;
                    continue;
                }

                var instance = instanceSearch.Value;

                if (!string.IsNullOrEmpty(targetGroupId))
                {
                    var settings = await ApplyGroupSchema(targetGroupId, instance.Settings);
                    instance.Settings = settings;
                    instance.SettingsModified = true;
                }

                instance.GroupId = targetGroupId;

                var save = await _instanceRepository.Update(instance);
                if (save.IsFailure)
                {
                    skipped++;
                    continue;
                }

                assigned++;
            }

            var groupName = string.IsNullOrWhiteSpace(group?.Name) ? targetGroupId : group.Name;
            var target = string.IsNullOrEmpty(targetGroupId) ? "без группы" : $"в группу «{groupName}»";

            return Result.Success(new GroupAssignResult
            {
                Assigned = assigned,
                Skipped = skipped,
                Description = $"Назначено {target}: {assigned}, пропущено: {skipped}"
            });
        }
        catch (Exception ex)
        {
            return Result.Failure<GroupAssignResult>(ex.Message);
        }
    }

    private async Task<(bool needUpdate, string updateHash)> ResolveAvailableUpdate(
        InstanceEntity instance,
        FmuApiSetting settings)
    {
        if (!string.IsNullOrWhiteSpace(instance.ForcedUpdateId))
        {
            var forced = await _softwareVersionsManager.Value.ById(instance.ForcedUpdateId);
            if (forced.IsSuccess)
                return (true, forced.Value.Sha256);

            instance.ForcedUpdateId = string.Empty;
            await _instanceRepository.Update(instance);
        }

        if (!await AutoUpdateAllowed(instance))
            return (false, string.Empty);

        return await _softwareVersionsManager.Value.NeedUpdate(
            instance.NodeInformation.Os,
            instance.NodeInformation.Architecture,
            settings.Version,
            settings.Assembly);
    }

    private async Task ClearForcedUpdateIfDownloadCompleted(InstanceEntity instance, SoftwareUpdateFileDownload download)
    {
        if (download.TotalLength <= 0 || download.To < download.TotalLength - 1)
            return;

        instance.ForcedUpdateId = string.Empty;
        await _instanceRepository.Update(instance);
    }

    private async Task<FmuApiSetting> ResolveSettingsForSave(InstanceEntity instance, FmuApiSetting incoming)
    {
        if (!instance.SettingsModified)
            return incoming;

        if (GroupSettingsApply.HasSnapshot(instance.Settings))
            return instance.Settings;

        return await ApplyGroupSchema(instance.GroupId, incoming);
    }

    private async Task<FmuApiSetting> ApplyGroupSchema(string groupId, FmuApiSetting source)
    {
        if (string.IsNullOrEmpty(groupId))
            return source;

        var groupSearch = await _instanceGroupRepository.GetById(groupId);
        if (groupSearch.IsFailure || string.IsNullOrEmpty(groupSearch.Value.SettingsSchemaId))
            return source;

        var schemaSearch = await _settingsSchemaRepository.GetById(groupSearch.Value.SettingsSchemaId);
        if (schemaSearch.IsFailure)
            return source;

        return GroupSettingsApply.Apply(
            source,
            schemaSearch.Value.HttpRequestTimeouts,
            schemaSearch.Value.GisMtProductMappings,
            schemaSearch.Value.HostsToPing,
            schemaSearch.Value.SaleControl ?? new SaleControlSettings());
    }

    /// <summary>
    /// Приводит отбор к виду, который понимает репозиторий:
    /// значение без группы превращается во флаг WithoutGroup, а не в идентификатор группы.
    /// </summary>
    private static InstanceListFilter NormalizeFilter(InstanceListFilter filter)
    {
        if (!string.Equals(filter.GroupId, InstanceListFilter.WithoutGroupValue, StringComparison.Ordinal))
            return filter;

        return filter with { GroupId = string.Empty, WithoutGroup = true };
    }

    private async Task<Result<PaginatedResponse<InstanceEntity>>> ListedByGroups(
        int pageNumber,
        int pageSize,
        InstanceListFilter filter,
        VisibilityScope scope)
    {
        if (filter.WithoutGroup ||
            (!string.IsNullOrEmpty(filter.GroupId) && !scope.AllowsGroup(filter.GroupId)))
        {
            return Result.Success(InstancePage([], pageNumber, pageSize));
        }

        var ids = string.IsNullOrEmpty(filter.GroupId)
            ? scope.GroupIds.ToList()
            : new List<string> { filter.GroupId };
        var loaded = await _instanceRepository.ByGroupIds(ids);
        if (loaded.IsFailure)
            return Result.Failure<PaginatedResponse<InstanceEntity>>(loaded.Error);

        var matched = loaded.Value
            .Where(instance => InstanceListMatch.Fits(instance, filter))
            .OrderBy(instance => instance.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(instance => instance.Id, StringComparer.Ordinal)
            .ToList();

        return Result.Success(InstancePage(matched, pageNumber, pageSize));
    }

    private static PaginatedResponse<InstanceEntity> InstancePage(
        List<InstanceEntity> items,
        int pageNumber,
        int pageSize)
    {
        var size = pageSize <= 0 ? 50 : pageSize;
        var page = pageNumber <= 0 ? 1 : pageNumber;
        return new PaginatedResponse<InstanceEntity>
        {
            Content = items.Skip((page - 1) * size).Take(size).ToList(),
            TotalCount = items.Count,
            CurrentPage = page,
            PageSize = size,
            ListEnabled = true
        };
    }

    private async Task<bool> CanSee(InstanceEntity instance)
    {
        var scope = await _visibility.Current();
        return scope.AllowsGroup(instance.GroupId);
    }

    private async Task<bool> AutoUpdateAllowed(InstanceEntity instance)
    {
        if (string.IsNullOrEmpty(instance.GroupId))
            return false;

        var groupSearch = await _instanceGroupRepository.GetById(instance.GroupId);
        if (groupSearch.IsFailure)
            return false;

        return AutoUpdatePolicy.IsAllowed(groupSearch.Value);
    }

    private async Task<Dictionary<string, string>> ResolveGroupNames(IEnumerable<string> groupIds)
    {
        var ids = groupIds
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (ids.Count == 0)
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var groups = await _instanceGroupRepository.ByListId(ids);
        return groups.ToDictionary(group => group.Id, group => group.Name, StringComparer.OrdinalIgnoreCase);
    }

    private async Task<IReadOnlyCollection<string>> OrganizationIdsForInstance(InstanceEntity instance)
    {
        if (string.IsNullOrEmpty(instance.GroupId))
            return [];

        var group = await _instanceGroupRepository.GetById(instance.GroupId);
        if (group.IsFailure)
            return [];

        return group.Value.OrganizationIds ?? [];
    }

    private static bool OsArchMatches(NodeInformation node, SoftwareUpdateFilesEntity update)
    {
        if (string.IsNullOrWhiteSpace(node.Os) || string.IsNullOrWhiteSpace(node.Architecture))
            return false;

        return string.Equals(node.Os, update.Os, StringComparison.OrdinalIgnoreCase)
               && string.Equals(node.Architecture, update.Architecture, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Берёт расписание схемы группы, если включено индивидуальное; иначе глобальные настройки распространения.
    /// </summary>
    private async Task<ResolvedUpdateSchedule> ResolveUpdateSchedule(
        InstanceEntity instance,
        SoftwareUpdateSettings global)
    {
        UpdateScheduleSettings? schemaSchedule = null;

        if (!string.IsNullOrEmpty(instance.GroupId))
        {
            var groupSearch = await _instanceGroupRepository.GetById(instance.GroupId);
            if (groupSearch.IsSuccess && !string.IsNullOrEmpty(groupSearch.Value.SettingsSchemaId))
            {
                var schemaSearch = await _settingsSchemaRepository.GetById(groupSearch.Value.SettingsSchemaId);
                if (schemaSearch.IsSuccess)
                    schemaSchedule = schemaSearch.Value.UpdateSchedule;
            }
        }

        return UpdateDownloadSchedule.Resolve(global, schemaSchedule);
    }

    private static CentralServerProperties CreateCentralServerProperties(
        SoftwareUpdateSettings settings,
        ResolvedUpdateSchedule schedule) =>
        new()
        {
            ExchangeServerAddresses = settings.ExchangeServerAddresses,
            ExchangeRequestInterval = settings.ExchangeRequestInterval,
            SchedulerUpdateDownload = schedule.Intervals.ToList(),
        };

    public async Task<Result<List<InstanceMonitoringInformation>>> OfflineInstance(DateTime toDate)
    {
        var offLineInstances = await _instanceRepository.OfflineInstances(toDate);
        
        if (offLineInstances.IsFailure)
            return Result.Failure<List<InstanceMonitoringInformation>>(offLineInstances.Error);
        
        List<InstanceMonitoringInformation> content = [];

        foreach (var entity in offLineInstances.Value)
        {
            InstanceMonitoringInformation record = new()
            {
                Name = entity.Name,
                Token = entity.Id,
                Version = $"{entity.Settings.Version}.{entity.Settings.Assembly}",
                LastUpdated = entity.UpdatedAt,
                LocalModules = entity.LocalModules,
                TsPiots = entity.TsPiots,
            };

            content.Add(record);
        }
        
        return Result.Success(content);
    }

    public async Task<Result<List<InstanceMonitoringInformation>>> All()
    {
        var allEntities = await _instanceRepository.All();

        if (allEntities.IsFailure)
            return Result.Failure<List<InstanceMonitoringInformation>>(allEntities.Error);
        
        List<InstanceMonitoringInformation> content = [];
        
        foreach (var entity in allEntities.Value)
        {
            InstanceMonitoringInformation record = new()
            {
                Name = entity.Name,
                Token = entity.Id,
                Version = $"{entity.Settings.Version}.{entity.Settings.Assembly}",
                LastUpdated = entity.UpdatedAt,
                LocalModules = entity.LocalModules,
                TsPiots = entity.TsPiots,
            };

            content.Add(record);
        }
        
        return Result.Success(content);
    }
}