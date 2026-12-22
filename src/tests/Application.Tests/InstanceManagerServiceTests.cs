using Application.Instance.Services;
using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Configuration;
using Domain.Configuration.Interfaces;
using Domain.Dto.FmuApiExchangeData.DataPacket;
using Domain.Dto.FmuApiExchangeData.Request;
using Domain.Dto.Responces;
using Domain.Entitys.Instance;
using Domain.Entitys.Instance.Dto;
using Domain.Entitys.Instance.Interfaces;
using Domain.Entitys.InstanceGroup;
using Domain.Entitys.InstanceGroup.Dto;
using Domain.Entitys.Interfaces;
using Domain.Entitys.MarkCheckStatistics.Interfaces;
using Domain.Entitys.MarksCheckStatistic;
using Domain.Entitys.Organization;
using Domain.Entitys.Organization.Interfaces;
using Domain.Entitys.SettingsSchema;
using Domain.Entitys.SettingsSchema.Interfaces;
using Domain.TrueApiIntegration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;

namespace Application.Tests;

public class InstanceManagerServiceTests
{
    /// <summary>
    /// Удаление узла снимает и его статистику проверок, в том числе документы без nodeId.
    /// </summary>
    [Fact]
    public async Task Delete_удаляет_статистику_инстанса()
    {
        var instances = new FakeInstanceRepository();
        instances.Store["shop-1"] = new InstanceEntity { Id = "shop-1" };
        instances.Store["shop-2"] = new InstanceEntity { Id = "shop-2" };

        var date = new DateTimeOffset(DateTime.Today).ToUnixTimeSeconds();
        var stats = new FakeStatisticsRepository();
        stats.Records.Add(new MarkCheckStatisticsEntity
        {
            Id = $"shop-1_{date}",
            NodeId = "shop-1",
            Date = date
        });
        stats.Records.Add(new MarkCheckStatisticsEntity
        {
            Id = $"shop-1_{date + 86400}",
            NodeId = "",
            Date = date + 86400
        });
        stats.Records.Add(new MarkCheckStatisticsEntity
        {
            Id = $"shop-2_{date}",
            NodeId = "shop-2",
            Date = date
        });

        var sut = CreateSut(instances, stats);

        var deleted = await sut.Delete("shop-1");

        Assert.True(deleted.IsSuccess);
        Assert.False(instances.Store.ContainsKey("shop-1"));
        Assert.DoesNotContain(stats.Records, record => record.ResolvedNodeId() == "shop-1");
        Assert.Contains(stats.Records, record => record.ResolvedNodeId() == "shop-2");
    }

    /// <summary>
    /// Пустой 400 без текста ошибки не даёт понять, что статистика не снялась.
    /// </summary>
    [Fact]
    public async Task Delete_отдаёт_ошибку_если_статистика_не_удалилась()
    {
        var instances = new FakeInstanceRepository();
        instances.Store["shop-1"] = new InstanceEntity { Id = "shop-1" };

        var stats = new FakeStatisticsRepository();
        stats.DeleteByNodeIdError = "БД недоступна сейчас";

        var sut = CreateSut(instances, stats);

        var result = await sut.Delete("shop-1");

        Assert.True(result.IsFailure);
        Assert.Equal("БД недоступна сейчас", result.Error);
        Assert.True(instances.Store.ContainsKey("shop-1"));
    }

    /// <summary>
    /// Сеанс обмена отдаёт токены только организаций группы инстанса.
    /// </summary>
    [Fact]
    public async Task Update_отдаёт_токен_TrueApi_по_группе()
    {
        var instances = new FakeInstanceRepository();
        instances.Store["shop-1"] = new InstanceEntity { Id = "shop-1", GroupId = "g1" };

        var organizations = new FakeOrganizationRepository();
        organizations.Store.Add(new OrganizationEntity { Id = "o1", Inn = "7701234567" });
        organizations.Store.Add(new OrganizationEntity { Id = "o2", Inn = "7707654321" });

        var groups = new FakeGroupRepository();
        groups.Store["g1"] = new InstanceGroupEntity
        {
            Id = "g1",
            OrganizationIds = ["o1"]
        };

        var expired = new DateTime(2026, 9, 12, 10, 0, 0);
        var state = new FakeApplicationState();
        state.Tokens.Add(new TrueApiToken { Inn = "7701234567", Token = "live-token", LiveUntil = expired });
        state.Tokens.Add(new TrueApiToken { Inn = "7707654321", Token = "other-token", LiveUntil = expired });

        var sut = CreateSut(instances, new FakeStatisticsRepository(), organizations, state, groups);
        var packet = JsonSerializer.Serialize(new DataPacket
        {
            Token = "shop-1",
            Data = JsonSerializer.Serialize(new Payload())
        });

        var result = await sut.UpdateFmuApiInstanceInformation(packet);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value.TrueApiTokens);
        Assert.Equal("7701234567", item.Inn);
        Assert.Equal("live-token", item.Token);
        Assert.Equal(expired, item.Expired);
    }

    /// <summary>
    /// Сеанс отдаёт x-api-key организаций группы: живой ключ или признак истечения.
    /// </summary>
    [Fact]
    public async Task Update_отдаёт_x_api_key_по_группе()
    {
        var instances = new FakeInstanceRepository();
        instances.Store["shop-1"] = new InstanceEntity { Id = "shop-1", GroupId = "g1" };

        var until = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Local);
        var organizations = new FakeOrganizationRepository();
        organizations.Store.Add(new OrganizationEntity
        {
            Id = "o1",
            Inn = "7701234567",
            XApiKeyExpiresAt = until,
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings { DigitalSignature = "serial" }
        });
        organizations.Store.Add(new OrganizationEntity
        {
            Id = "o2",
            Inn = "7707654321",
            XApiKeyExpiresAt = until,
            TrueApiIntegrationSettings = new TrueApiIntegrationSettings { DigitalSignature = "serial" }
        });

        var groups = new FakeGroupRepository();
        groups.Store["g1"] = new InstanceGroupEntity
        {
            Id = "g1",
            OrganizationIds = ["o1"]
        };

        var state = new FakeApplicationState();
        state.XApiKeysStore.Add(new TrueApiToken { Inn = "7701234567", Token = "cdn-key", LiveUntil = until });
        state.XApiKeysStore.Add(new TrueApiToken { Inn = "7707654321", Token = "other-key", LiveUntil = until });

        var sut = CreateSut(instances, new FakeStatisticsRepository(), organizations, state, groups);
        var packet = JsonSerializer.Serialize(new DataPacket
        {
            Token = "shop-1",
            Data = JsonSerializer.Serialize(new Payload())
        });

        var result = await sut.UpdateFmuApiInstanceInformation(packet);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value.XApiKeys);
        Assert.Equal("7701234567", item.Inn);
        Assert.Equal("cdn-key", item.XApiKey);
        Assert.False(item.XApiKeyExpired);
        Assert.Equal(until, item.ExpiresAt);
    }

    /// <summary>
    /// Новый инстанс не помечаем к выгрузке настроек.
    /// </summary>
    [Fact]
    public async Task CreateNew_не_ставит_выгрузку_настроек()
    {
        var instances = new FakeInstanceRepository();
        var sut = CreateSut(instances, new FakeStatisticsRepository());

        var created = await sut.CreateNew(new InstanceMonitoringInformation
        {
            Token = "shop-1",
            Name = "Магазин",
            SettingsModified = true
        });

        Assert.True(created);
        Assert.False(instances.Store["shop-1"].SettingsModified);
    }

    /// <summary>
    /// Назначение группы проставляет группу, накладывает схему группы и помечает настройки к выгрузке.
    /// </summary>
    [Fact]
    public async Task AssignGroup_назначает_группу_и_готовит_настройки()
    {
        var instances = new FakeInstanceRepository();
        instances.Store["shop-1"] = new InstanceEntity { Id = "shop-1" };

        var groups = new FakeGroupRepository();
        groups.Store["g1"] = new InstanceGroupEntity { Id = "g1", Name = "Магазины", SettingsSchemaId = "s1" };

        var schemas = new FakeSettingsSchemaRepository();
        schemas.Store["s1"] = new SettingsSchemaEntity
        {
            Id = "s1",
            HttpRequestTimeouts = new HttpRequestTimeouts { CdnRequestTimeout = 42 },
            SaleControl = new SaleControlSettings
            {
                CheckMarkingRequiredByEan = false,
                RecheckRequestedMarksEnabled = true,
                RecheckRequestedMarksTime = new TimeOnly(11, 30)
            }
        };

        var sut = CreateSut(instances, new FakeStatisticsRepository(), groups: groups, schemas: schemas);

        var result = await sut.AssignGroup(["shop-1"], "g1");

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Assigned);
        Assert.Equal(0, result.Value.Skipped);

        var instance = instances.Store["shop-1"];
        Assert.Equal("g1", instance.GroupId);
        Assert.True(instance.SettingsModified);
        Assert.Equal(42, instance.Settings.TimeOut.CdnRequest);
        Assert.Equal(false, instance.Settings.SaleControl.CheckMarkingRequiredByEan);
        Assert.Equal(true, instance.Settings.SaleControl.RecheckRequestedMarksEnabled);
        Assert.Equal(new TimeOnly(11, 30), instance.Settings.SaleControl.RecheckRequestedMarksTime);
    }

    /// <summary>
    /// Пустая группа снимает привязку и не помечает настройки к выгрузке.
    /// </summary>
    [Fact]
    public async Task AssignGroup_без_группы_снимает_привязку()
    {
        var instances = new FakeInstanceRepository();
        instances.Store["shop-1"] = new InstanceEntity { Id = "shop-1", GroupId = "g1" };

        var sut = CreateSut(instances, new FakeStatisticsRepository());

        var result = await sut.AssignGroup(["shop-1"], "");

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Assigned);

        var instance = instances.Store["shop-1"];
        Assert.Equal(string.Empty, instance.GroupId);
        Assert.False(instance.SettingsModified);
    }

    /// <summary>
    /// Неизвестный токен не роняет операцию, а попадает в пропущенные.
    /// </summary>
    [Fact]
    public async Task AssignGroup_пропускает_неизвестный_инстанс()
    {
        var instances = new FakeInstanceRepository();
        instances.Store["shop-1"] = new InstanceEntity { Id = "shop-1" };

        var groups = new FakeGroupRepository();
        groups.Store["g1"] = new InstanceGroupEntity { Id = "g1" };

        var sut = CreateSut(instances, new FakeStatisticsRepository(), groups: groups);

        var result = await sut.AssignGroup(["shop-1", "ghost"], "g1");

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Assigned);
        Assert.Equal(1, result.Value.Skipped);
        Assert.Equal("g1", instances.Store["shop-1"].GroupId);
    }

    /// <summary>
    /// Несуществующая группа — ошибка, а не молчаливое назначение.
    /// </summary>
    [Fact]
    public async Task AssignGroup_отдаёт_ошибку_для_неизвестной_группы()
    {
        var instances = new FakeInstanceRepository();
        instances.Store["shop-1"] = new InstanceEntity { Id = "shop-1" };

        var sut = CreateSut(instances, new FakeStatisticsRepository());

        var result = await sut.AssignGroup(["shop-1"], "ghost");

        Assert.True(result.IsFailure);
        Assert.Contains("ghost", result.Error);
        Assert.Equal(string.Empty, instances.Store["shop-1"].GroupId);
    }

    /// <summary>
    /// Отбор «без группы» превращается в флаг, чтобы репозиторий не искал группу с таким идентификатором.
    /// </summary>
    [Fact]
    public async Task InstancesList_превращает_отбор_без_группы_во_флаг()
    {
        var instances = new FakeInstanceRepository();
        var sut = CreateSut(instances, new FakeStatisticsRepository());

        await sut.InstancesList(1, 50, new InstanceListFilter
        {
            GroupId = InstanceListFilter.WithoutGroupValue
        });

        var applied = instances.LastFilter;
        Assert.NotNull(applied);
        Assert.True(applied!.WithoutGroup);
        Assert.Equal(string.Empty, applied.GroupId);
    }

    private static InstanceManagerService CreateSut(
        FakeInstanceRepository instances,
        FakeStatisticsRepository stats,
        FakeOrganizationRepository? organizations = null,
        FakeApplicationState? state = null,
        FakeGroupRepository? groups = null,
        ISettingsSchemaRepository? schemas = null)
        => new(
            NullLogger<IInstanceManagerService>.Instance,
            instances,
            groups ?? new FakeGroupRepository(),
            schemas ?? new UnusedSettingsSchemaRepository(),
            new ServiceCollection().BuildServiceProvider(),
            stats,
            new StubParametersService(),
            organizations ?? new FakeOrganizationRepository(),
            state ?? new FakeApplicationState());

    private sealed class FakeInstanceRepository : IInstanceRepository
    {
        public Dictionary<string, InstanceEntity> Store { get; } = new();

        public InstanceListFilter? LastFilter { get; private set; }

        public Task<Result> Update(InstanceEntity instance) => Task.FromResult(Result.Success());

        public Task<Result<InstanceEntity>> ByToken(string token)
            => Task.FromResult(Store.TryGetValue(token, out var entity)
                ? Result.Success(entity)
                : Result.Failure<InstanceEntity>($"Не найден fmu-api с токеном {token}"));

        public Task<Result<PaginatedResponse<InstanceEntity>>> List(
            int pageNumber, int pageSize, InstanceListFilter filter)
        {
            LastFilter = filter;

            return Task.FromResult(Result.Success(new PaginatedResponse<InstanceEntity>
            {
                Content = [],
                CurrentPage = pageNumber,
                PageSize = pageSize,
                TotalCount = 0
            }));
        }

        public Task<Result<bool>> CreateInstance(InstanceEntity instance)
        {
            Store[instance.Id] = instance;
            return Task.FromResult(Result.Success(true));
        }

        public Task<Result<bool>> DeleteInstance(InstanceEntity instance)
        {
            Store.Remove(instance.Id);
            return Task.FromResult(Result.Success(true));
        }

        public Task<Result<List<InstanceEntity>>> OfflineInstances(DateTime toDate)
            => throw new NotImplementedException();

        public Task<Result<List<InstanceEntity>>> All() => throw new NotImplementedException();

        public Task<Result<List<InstanceEntity>>> ByGroupIds(IReadOnlyList<string> groupIds)
            => throw new NotImplementedException();

        public Task<Result> ClearGroupLink(string groupId) => throw new NotImplementedException();
    }

    private sealed class FakeStatisticsRepository : IMarksCheckStatisticRepository
    {
        public List<MarkCheckStatisticsEntity> Records { get; } = [];
        public string? DeleteByNodeIdError { get; set; }

        public Task<Result> CreateNew(MarkCheckStatisticsEntity statisticsEntity)
            => throw new NotImplementedException();

        public Task<Result> AddRange(List<MarkCheckStatisticsEntity> markCheckStatisticsEntities)
            => Task.FromResult(Result.Success());

        public Task<Result> Delete(string entityId) => throw new NotImplementedException();

        public Task<Result> DeleteByNodeId(string nodeId)
        {
            if (!string.IsNullOrEmpty(DeleteByNodeIdError))
                return Task.FromResult(Result.Failure(DeleteByNodeIdError));

            Records.RemoveAll(record => record.ResolvedNodeId() == nodeId);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<List<MarkCheckStatisticsEntity>>> GetByDateRange(DateTime dateFrom, DateTime dateTo)
            => throw new NotImplementedException();
    }

    private sealed class FakeGroupRepository : IInstanceGroupRepository
    {
        public Dictionary<string, InstanceGroupEntity> Store { get; } = new();

        public Task<Result> Create(InstanceGroupEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(InstanceGroupEntity entity) => throw new NotImplementedException();

        public Task<Result<InstanceGroupEntity>> GetById(string id)
            => Task.FromResult(Store.TryGetValue(id, out var entity)
                ? Result.Success(entity)
                : Result.Failure<InstanceGroupEntity>($"Группа {id} не найдена"));

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<InstanceGroupEntity>> List(int pageNumber, int pageSize)
            => throw new NotImplementedException();

        public Task<List<InstanceGroupEntity>> All() => Task.FromResult(Store.Values.ToList());

        public Task<List<InstanceGroupEntity>> ByListId(List<string> ids) => throw new NotImplementedException();

        public Task<Result> ClearSettingsSchemaLink(string settingsSchemaId)
            => throw new NotImplementedException();

        public Task<Result> ClearOrganizationLink(string organizationId)
            => throw new NotImplementedException();

        public Task<Result> SaveCheckerSettings(string groupId, byte[] content)
            => throw new NotImplementedException();

        public Task<Result> DeleteCheckerSettings(string groupId)
            => throw new NotImplementedException();

        public Task<Result<CheckerSettingsRead>> ReadCheckerSettings(string groupId)
            => throw new NotImplementedException();

        public Task<Result<bool>> HasCheckerSettings(string groupId)
            => throw new NotImplementedException();
    }

    private sealed class UnusedSettingsSchemaRepository : ISettingsSchemaRepository
    {
        public Task<Result> Create(SettingsSchemaEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(SettingsSchemaEntity entity) => throw new NotImplementedException();

        public Task<Result<SettingsSchemaEntity>> GetById(string id) => throw new NotImplementedException();

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<SettingsSchemaEntity>> List(int pageNumber, int pageSize)
            => throw new NotImplementedException();

        public Task<List<SettingsSchemaEntity>> All() => throw new NotImplementedException();

        public Task<List<SettingsSchemaEntity>> ByListId(List<string> ids) => throw new NotImplementedException();
    }

    private sealed class FakeSettingsSchemaRepository : ISettingsSchemaRepository
    {
        public Dictionary<string, SettingsSchemaEntity> Store { get; } = new();

        public Task<Result> Create(SettingsSchemaEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(SettingsSchemaEntity entity) => throw new NotImplementedException();

        public Task<Result<SettingsSchemaEntity>> GetById(string id)
            => Task.FromResult(Store.TryGetValue(id, out var entity)
                ? Result.Success(entity)
                : Result.Failure<SettingsSchemaEntity>($"Схема {id} не найдена"));

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<SettingsSchemaEntity>> List(int pageNumber, int pageSize)
            => throw new NotImplementedException();

        public Task<List<SettingsSchemaEntity>> All() => Task.FromResult(Store.Values.ToList());

        public Task<List<SettingsSchemaEntity>> ByListId(List<string> ids)
            => Task.FromResult(ids.Where(Store.ContainsKey).Select(id => Store[id]).ToList());
    }

    private sealed class StubParametersService : IParametersService
    {
        public Task<Parameters> Current() => Task.FromResult(new Parameters());

        public Task<bool> Update(Parameters parameters) => throw new NotImplementedException();
    }

    private sealed class FakeOrganizationRepository : IOrganizationRepository
    {
        public List<OrganizationEntity> Store { get; } = [];

        public Task<Result> Create(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result<OrganizationEntity>> GetById(string id) => throw new NotImplementedException();

        public Task<Result<OrganizationEntity>> GetByInn(string inn) => throw new NotImplementedException();

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<OrganizationEntity>> List(int pageNumber, int pageSize)
            => throw new NotImplementedException();

        public Task<List<OrganizationEntity>> All() => Task.FromResult(Store);
    }

    private sealed class FakeApplicationState : IApplicationState
    {
        public List<TrueApiToken> Tokens { get; } = [];

        public void DbStateUpdate(bool isOnline) { }
        public bool DbState() => true;
        public void UpdateNeedRestart(bool need) { }
        public bool NeedRestart() => false;
        public void UpdateTrueApiToken(string inn, string token, DateTime lifeUntil) { }
        public TrueApiToken TrueApiToken(string inn) => new();
        public IReadOnlyList<TrueApiToken> TrueApiTokens() => Tokens;
        public List<TrueApiToken> XApiKeysStore { get; } = [];
        public void UpdateXApiKey(string inn, string key, DateTime lifeUntil) { }
        public TrueApiToken XApiKey(string inn) => new();
        public IReadOnlyList<TrueApiToken> XApiKeys() => XApiKeysStore;
        public void PostponeXApiKey(string inn, DateTime nextAttempt) { }
        public DateTime? XApiKeyPostponedUntil(string inn) => null;
        public void ClearXApiKeyPostpone(string inn) { }
        public void MarkGisMtPushPending() { }
        public bool GisMtPushPending() => false;
        public void ClearGisMtPushPending() { }
    }
}
