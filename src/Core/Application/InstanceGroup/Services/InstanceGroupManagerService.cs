using CSharpFunctionalExtensions;
using Domain.Attributes;
using Domain.Authentication;
using Domain.Bot;
using Domain.Configuration.Interfaces;
using Domain.Dto.Responces;
using Domain.Entitys.Instance.Dto;
using Domain.Entitys.Instance.Interfaces;
using Domain.Entitys.InstanceGroup;
using Domain.Entitys.InstanceGroup.Dto;
using Domain.Entitys.InstanceGroup.Interfaces;
using Domain.Entitys.Interfaces;
using Application.SettingsSchema;
using Domain.Entitys.SettingsSchema;
using Domain.Entitys.SettingsSchema.Dto;
using Domain.Entitys.SettingsSchema.Interfaces;

namespace Application.InstanceGroup.Services;

[AutoRegisterService]
public class InstanceGroupManagerService : IInstanceGroupManagerService
{
    private const int OnlineIntervalMultiplier = 3;

    private readonly IInstanceGroupRepository _repository;
    private readonly IInstanceRepository _instanceRepository;
    private readonly IInstanceManagerService _instanceManagerService;
    private readonly ISettingsSchemaRepository _settingsSchemaRepository;
    private readonly IParametersService _parametersService;
    private readonly IMessageServiceFactory _messageServiceFactory;
    private readonly ICurrentVisibility _visibility;

    public InstanceGroupManagerService(
        IInstanceGroupRepository repository,
        IInstanceRepository instanceRepository,
        IInstanceManagerService instanceManagerService,
        ISettingsSchemaRepository settingsSchemaRepository,
        IParametersService parametersService,
        IMessageServiceFactory messageServiceFactory,
        ICurrentVisibility? visibility = null)
    {
        _repository = repository;
        _instanceRepository = instanceRepository;
        _instanceManagerService = instanceManagerService;
        _settingsSchemaRepository = settingsSchemaRepository;
        _parametersService = parametersService;
        _messageServiceFactory = messageServiceFactory;
        _visibility = visibility ?? UnrestrictedVisibility.Instance;
    }

    public async Task<Result> Create(InstanceGroupView data)
    {
        data.AlertChannel ??= AlertChannel.Disabled();
        if (data.AlertChannel.IsEnabled && data.AlertChannel.ChatId == 0)
            return Result.Failure("ID чата не может быть 0");

        var exist = await _repository.GetById(data.Id);

        if (exist.IsSuccess)
        {
            var visible = await RequireGroups([exist.Value.Id]);
            if (visible.IsFailure)
                return visible;

            Apply(exist.Value, data);
            return await _repository.Update(exist.Value);
        }

        var entity = new InstanceGroupEntity { Id = data.Id };
        Apply(entity, data);
        return await _repository.Create(entity);
    }

    public async Task<Result> Update(InstanceGroupView data)
    {
        var visible = await RequireGroups([data.Id]);
        if (visible.IsFailure)
            return visible;

        data.AlertChannel ??= AlertChannel.Disabled();
        if (data.AlertChannel.IsEnabled && data.AlertChannel.ChatId == 0)
            return Result.Failure("ID чата не может быть 0");

        var exist = await _repository.GetById(data.Id);
        if (exist.IsFailure)
            return Result.Failure(exist.Error);

        Apply(exist.Value, data);
        return await _repository.Update(exist.Value);
    }

    public async Task<Result> Delete(string id)
    {
        var visible = await RequireGroups([id]);
        if (visible.IsFailure)
            return visible;

        var clearLinks = await _instanceRepository.ClearGroupLink(id);
        if (clearLinks.IsFailure)
            return Result.Failure($"Ошибка очистки ссылок на группу {id}: {clearLinks.Error}");

        var exist = await _repository.GetById(id);
        if (exist.IsFailure)
            return Result.Failure(exist.Error);

        return await _repository.Delete(id);
    }

    public async Task<PaginatedResponse<InstanceGroupView>> List(int pageNumber, int pageSize)
    {
        var scope = await _visibility.Current();
        var entityList = scope.AllGroups
            ? await _repository.List(pageNumber, pageSize)
            : Page(
                (await _repository.All()).Where(item => scope.AllowsGroup(item.Id)).ToList(),
                pageNumber,
                pageSize);
        var counts = await CountInstancesByGroup();
        var schemaNames = await ResolveSchemaNames(entityList.Content.Select(entity => entity.SettingsSchemaId));

        var content = entityList.Content.Select(entity => ToView(
            entity,
            counts.TryGetValue(entity.Id, out var groupCounts) ? groupCounts : (0, 0),
            schemaNames.GetValueOrDefault(entity.SettingsSchemaId, string.Empty)));

        return new PaginatedResponse<InstanceGroupView>
        {
            Description = entityList.Description,
            ListEnabled = entityList.ListEnabled,
            TotalCount = entityList.TotalCount,
            PageSize = entityList.PageSize,
            CurrentPage = entityList.CurrentPage,
            Content = content
        };
    }

    public async Task<Result<ForceUpdateResult>> AssignForcedUpdate(IReadOnlyList<string> groupIds, string updateId)
    {
        if (groupIds == null || groupIds.Count == 0)
            return Result.Failure<ForceUpdateResult>("Не выбраны группы");

        var visible = await RequireGroups(groupIds);
        if (visible.IsFailure)
            return Result.Failure<ForceUpdateResult>(visible.Error);

        if (string.IsNullOrWhiteSpace(updateId))
            return Result.Failure<ForceUpdateResult>("Не указан идентификатор обновления");

        var instances = await _instanceRepository.ByGroupIds(groupIds);
        if (instances.IsFailure)
            return Result.Failure<ForceUpdateResult>(instances.Error);

        var tokens = instances.Value
            .Select(instance => instance.Id)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (tokens.Count == 0)
            return Result.Failure<ForceUpdateResult>("В выбранных группах нет инстансов");

        return await _instanceManagerService.AssignForcedUpdate(tokens, updateId);
    }

    public async Task<Result<ForceUpdateResult>> ExportSettings(IReadOnlyList<string> groupIds)
    {
        if (groupIds == null || groupIds.Count == 0)
            return Result.Failure<ForceUpdateResult>("Не выбраны группы");

        var visible = await RequireGroups(groupIds);
        if (visible.IsFailure)
            return Result.Failure<ForceUpdateResult>(visible.Error);

        var groups = await _repository.ByListId(groupIds.ToList());
        if (groups.Count == 0)
            return Result.Failure<ForceUpdateResult>("Группы не найдены");

        var assigned = 0;
        var skipped = 0;

        foreach (var group in groups)
        {
            if (string.IsNullOrWhiteSpace(group.SettingsSchemaId))
                return Result.Failure<ForceUpdateResult>($"У группы «{group.Name}» не назначена схема настроек");

            var schemaSearch = await _settingsSchemaRepository.GetById(group.SettingsSchemaId);
            if (schemaSearch.IsFailure)
                return Result.Failure<ForceUpdateResult>($"Схема группы «{group.Name}» не найдена: {schemaSearch.Error}");

            var instances = await _instanceRepository.ByGroupIds([group.Id]);
            if (instances.IsFailure)
                return Result.Failure<ForceUpdateResult>(instances.Error);

            if (instances.Value.Count == 0)
            {
                skipped++;
                continue;
            }

            foreach (var instance in instances.Value)
            {
                instance.Settings = GroupSettingsApply.Apply(
                    instance.Settings,
                    schemaSearch.Value.HttpRequestTimeouts,
                    schemaSearch.Value.GisMtProductMappings,
                    schemaSearch.Value.HostsToPing,
                    schemaSearch.Value.SaleControl ?? new SaleControlSettings());
                instance.SettingsModified = true;

                var save = await _instanceRepository.Update(instance);
                if (save.IsFailure)
                {
                    skipped++;
                    continue;
                }

                assigned++;
            }
        }

        if (assigned == 0 && skipped == 0)
            return Result.Failure<ForceUpdateResult>("В выбранных группах нет инстансов");

        return Result.Success(new ForceUpdateResult
        {
            Assigned = assigned,
            Skipped = skipped,
            Description = $"Назначено: {assigned}, пропущено: {skipped}"
        });
    }

    public async Task<List<GroupLink>> AllLinks()
    {
        var scope = await _visibility.Current();
        var groups = await _repository.All();

        return groups
            .Where(group => scope.AllowsGroup(group.Id))
            .Select(group => new GroupLink
        {
            Id = group.Id,
            Name = group.Name
        }).ToList();
    }

    public async Task<Result> TestChannel(AlertChannel channel)
    {
        if (!channel.IsEnabled)
            return Result.Failure("Бот не подключен");
        if (channel.ChatId == 0)
            return Result.Failure("ID чата не может быть 0");

        var service = _messageServiceFactory.For(channel.Provider);
        if (service.IsFailure)
            return Result.Failure(service.Error);

        return await service.Value.Send(
            channel.BotToken,
            channel.ChatId,
            "Халло, мир!%0AСЧАСТЬЕ ДЛЯ ВСЕХ, ДАРОМ, И ПУСТЬ НИКТО НЕ УЙДЁТ ОБИЖЕННЫМ!");
    }

    public async Task<Result> SaveCheckerSettings(string groupId, byte[] content)
    {
        var visible = await RequireGroups([groupId]);
        if (visible.IsFailure)
            return visible;

        if (string.IsNullOrWhiteSpace(groupId))
            return Result.Failure(CheckerSettingsAttachment.GroupNotFoundMessage);

        if (content.LongLength > CheckerSettingsAttachment.MaxBytes)
            return Result.Failure(CheckerSettingsAttachment.TooLargeMessage);

        var exist = await _repository.GetById(groupId);
        if (exist.IsFailure)
            return Result.Failure(GroupAccessError(exist.Error));

        if (!CheckerSettingsFile.IsJsonObject(content))
            return Result.Failure(CheckerSettingsAttachment.InvalidJsonMessage);

        return await _repository.SaveCheckerSettings(groupId, content);
    }

    public async Task<Result> DeleteCheckerSettings(string groupId)
    {
        var visible = await RequireGroups([groupId]);
        if (visible.IsFailure)
            return visible;

        if (string.IsNullOrWhiteSpace(groupId))
            return Result.Failure(CheckerSettingsAttachment.GroupNotFoundMessage);

        var exist = await _repository.GetById(groupId);
        if (exist.IsFailure)
            return Result.Failure(GroupAccessError(exist.Error));

        return await _repository.DeleteCheckerSettings(groupId);
    }

    public async Task<Result<bool>> HasCheckerSettings(string groupId)
    {
        var visible = await RequireGroups([groupId]);
        if (visible.IsFailure)
            return Result.Failure<bool>(visible.Error);

        if (string.IsNullOrWhiteSpace(groupId))
            return Result.Failure<bool>(CheckerSettingsAttachment.GroupNotFoundMessage);

        var exist = await _repository.GetById(groupId);
        if (exist.IsFailure)
            return Result.Failure<bool>(GroupAccessError(exist.Error));

        return await _repository.HasCheckerSettings(groupId);
    }

    // Couch и фейк помечают отсутствие документа словами «не найдена».
    // Остальные ошибки чтения — сбой базы, их нельзя подменять.
    private static string GroupAccessError(string error)
        => error.Contains("не найдена", StringComparison.OrdinalIgnoreCase)
            ? CheckerSettingsAttachment.GroupNotFoundMessage
            : error;

    private static void Apply(InstanceGroupEntity entity, InstanceGroupView data)
    {
        entity.Name = data.Name;
        entity.AutoUpdateAllowed = data.AutoUpdateAllowed;
        entity.SettingsSchemaId = data.SettingsSchema?.Id ?? string.Empty;
        entity.OrganizationIds = (data.OrganizationIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        entity.AlertChannel = data.AlertChannel ?? AlertChannel.Disabled();
    }

    private static InstanceGroupView ToView(
        InstanceGroupEntity entity,
        (int Total, int Online) counts,
        string schemaName) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        AutoUpdateAllowed = entity.AutoUpdateAllowed,
        InstancesTotal = counts.Total,
        InstancesOnline = counts.Online,
        SettingsSchema = new SettingsSchemaLink
        {
            Id = entity.SettingsSchemaId,
            Name = schemaName
        },
        OrganizationIds = entity.OrganizationIds ?? [],
        AlertChannel = entity.AlertChannel ?? AlertChannel.Disabled(),
        HasCheckerSettings = entity.HasCheckerSettings
    };

    private async Task<Dictionary<string, string>> ResolveSchemaNames(IEnumerable<string> schemaIds)
    {
        var ids = schemaIds
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (ids.Count == 0)
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var schemas = await _settingsSchemaRepository.ByListId(ids);
        return schemas.ToDictionary(schema => schema.Id, schema => schema.Name, StringComparer.OrdinalIgnoreCase);
    }

    private async Task<Dictionary<string, (int Total, int Online)>> CountInstancesByGroup()
    {
        var counts = new Dictionary<string, (int Total, int Online)>(StringComparer.OrdinalIgnoreCase);
        var instances = await _instanceRepository.All();
        if (instances.IsFailure)
            return counts;

        var interval = (await _parametersService.Current()).SoftwareUpdateSettings.ExchangeRequestInterval;
        if (interval <= 0)
            interval = 60;

        var onlineAfter = DateTime.Now.AddSeconds(-interval * OnlineIntervalMultiplier);

        foreach (var instance in instances.Value)
        {
            if (string.IsNullOrEmpty(instance.GroupId))
                continue;

            counts.TryGetValue(instance.GroupId, out var current);
            var online = instance.UpdatedAt >= onlineAfter ? 1 : 0;
            counts[instance.GroupId] = (current.Total + 1, current.Online + online);
        }

        return counts;
    }

    private async Task<Result> RequireGroups(IEnumerable<string> ids)
    {
        var scope = await _visibility.Current();
        return ids.All(scope.AllowsGroup)
            ? Result.Success()
            : Result.Failure(RoleAccess.Denied);
    }

    private static PaginatedResponse<InstanceGroupEntity> Page(
        List<InstanceGroupEntity> items,
        int pageNumber,
        int pageSize)
    {
        var size = pageSize <= 0 ? 50 : pageSize;
        var page = pageNumber <= 0 ? 1 : pageNumber;
        return new PaginatedResponse<InstanceGroupEntity>
        {
            Content = items.Skip((page - 1) * size).Take(size).ToList(),
            TotalCount = items.Count,
            CurrentPage = page,
            PageSize = size,
            ListEnabled = true
        };
    }
}
