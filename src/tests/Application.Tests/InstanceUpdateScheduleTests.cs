using Application.Instance.Services;
using Application.SoftwareUpdates.Interfaces;
using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Configuration;
using Domain.Configuration.Interfaces;
using Domain.Configuration.Options;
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
using Domain.Entitys.SoftwareUpdateFiles;
using Domain.TrueApiIntegration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;

namespace Application.Tests;

public class InstanceUpdateScheduleTests
{
    [Fact]
    public async Task Update_индивидуальное_расписание_вне_интервала_скрывает_обновление()
    {
        var world = World.WithIndividualSchedule(IntervalOutsideNow());
        world.Parameters.SoftwareUpdateSettings.SchedulerUpdateDownload = [];

        var result = await world.Sut.UpdateFmuApiInstanceInformation(world.Packet());

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.SoftwareUpdateAvailable);
        Assert.Equal(string.Empty, result.Value.UpdateHash);
    }

    [Fact]
    public async Task Update_индивидуальное_расписание_внутри_интервала_отдаёт_обновление()
    {
        var world = World.WithIndividualSchedule(IntervalCoveringNow());
        world.Parameters.SoftwareUpdateSettings.RestrictUpdatesOutsideSchedule = true;
        world.Parameters.SoftwareUpdateSettings.SchedulerUpdateDownload = [IntervalOutsideNow()];

        var result = await world.Sut.UpdateFmuApiInstanceInformation(world.Packet());

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.SoftwareUpdateAvailable);
        Assert.Equal("abc", result.Value.UpdateHash);
    }

    [Fact]
    public async Task Update_индивидуальное_расписание_отдаёт_интервалы_схемы()
    {
        var schemaInterval = IntervalCoveringNow();
        var world = World.WithIndividualSchedule(schemaInterval);
        world.Parameters.SoftwareUpdateSettings.SchedulerUpdateDownload = [IntervalOutsideNow()];

        var result = await world.Sut.UpdateFmuApiInstanceInformation(world.Packet());

        Assert.True(result.IsSuccess);
        var interval = Assert.Single(result.Value.CentralServerProperties!.SchedulerUpdateDownload);
        Assert.Equal(schemaInterval.BeginTime, interval.BeginTime);
        Assert.Equal(schemaInterval.EndTime, interval.EndTime);
    }

    [Fact]
    public async Task Update_без_индивидуального_расписания_смотрит_глобальное_окно()
    {
        var world = World.WithIndividualSchedule(IntervalCoveringNow(), individual: false);
        world.Parameters.SoftwareUpdateSettings.RestrictUpdatesOutsideSchedule = true;
        world.Parameters.SoftwareUpdateSettings.SchedulerUpdateDownload = [IntervalOutsideNow()];

        var result = await world.Sut.UpdateFmuApiInstanceInformation(world.Packet());

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.SoftwareUpdateAvailable);
    }

    [Fact]
    public async Task FmuApiUpdate_вне_интервала_схемы_отказывает()
    {
        var world = World.WithIndividualSchedule(IntervalOutsideNow());
        world.Parameters.SoftwareUpdateSettings.SchedulerUpdateDownload = [];

        var result = await world.Sut.FmuApiUpdate("shop-1", rangeFrom: null);

        Assert.True(result.IsFailure);
        Assert.Contains("интервал", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FmuApiUpdate_внутри_интервала_схемы_отдаёт_файл()
    {
        var world = World.WithIndividualSchedule(IntervalCoveringNow());
        world.Parameters.SoftwareUpdateSettings.RestrictUpdatesOutsideSchedule = true;
        world.Parameters.SoftwareUpdateSettings.SchedulerUpdateDownload = [IntervalOutsideNow()];

        var result = await world.Sut.FmuApiUpdate("shop-1", rangeFrom: null);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value.TotalLength);
    }

    private static ScheduleTimeInterval IntervalCoveringNow()
    {
        var now = TimeOnly.FromDateTime(DateTime.Now);
        var begin = now.AddMinutes(-30);
        var end = now.AddMinutes(30);
        if (begin > now)
            begin = TimeOnly.MinValue;
        if (end < now)
            end = new TimeOnly(23, 59, 59);

        return new ScheduleTimeInterval { Id = 1, BeginTime = begin, EndTime = end };
    }

    private static ScheduleTimeInterval IntervalOutsideNow()
    {
        var now = TimeOnly.FromDateTime(DateTime.Now);
        if (now.Hour < 12)
            return new ScheduleTimeInterval { Id = 2, BeginTime = new TimeOnly(22, 0), EndTime = new TimeOnly(23, 0) };

        return new ScheduleTimeInterval { Id = 2, BeginTime = new TimeOnly(1, 0), EndTime = new TimeOnly(2, 0) };
    }

    private sealed class World
    {
        public InstanceManagerService Sut { get; }
        public Parameters Parameters { get; }

        private World(InstanceManagerService sut, Parameters parameters)
        {
            Sut = sut;
            Parameters = parameters;
        }

        public string Packet() => JsonSerializer.Serialize(new DataPacket
        {
            Token = "shop-1",
            Data = JsonSerializer.Serialize(new Payload())
        });

        public static World WithIndividualSchedule(ScheduleTimeInterval interval, bool individual = true)
        {
            var instances = new FakeInstanceRepository();
            instances.Store["shop-1"] = new InstanceEntity
            {
                Id = "shop-1",
                GroupId = "g1",
                ForcedUpdateId = "u1"
            };

            var groups = new FakeGroupRepository();
            groups.Store["g1"] = new InstanceGroupEntity
            {
                Id = "g1",
                SettingsSchemaId = "s1",
                AutoUpdateAllowed = true
            };

            var schemas = new FakeSettingsSchemaRepository();
            schemas.Store["s1"] = new SettingsSchemaEntity
            {
                Id = "s1",
                UpdateSchedule = new UpdateScheduleSettings
                {
                    IndividualSchedule = individual,
                    SchedulerUpdateDownload = [interval]
                }
            };

            var parameters = new Parameters();
            var services = new ServiceCollection();
            services.AddSingleton<ISoftwareUpdatesManagerService>(new FakeSoftwareUpdates());

            var sut = new InstanceManagerService(
                NullLogger<IInstanceManagerService>.Instance,
                instances,
                groups,
                schemas,
                services.BuildServiceProvider(),
                new FakeStatisticsRepository(),
                new StubParametersService(parameters),
                new FakeOrganizationRepository(),
                new FakeApplicationState());

            return new World(sut, parameters);
        }
    }

    private sealed class FakeSoftwareUpdates : ISoftwareUpdatesManagerService
    {
        public Task<Result<PaginatedResponse<SoftwareUpdateFilesEntity>>> List(int pageNumber, int pageSize)
            => throw new NotImplementedException();

        public Task<Result<string>> Create(string data) => throw new NotImplementedException();

        public Task<Result<bool>> Delete(string id) => throw new NotImplementedException();

        public Task<Result<bool>> AttachFile(string id, IFormFile file) => throw new NotImplementedException();

        public Task<(bool, string)> NeedUpdate(string os, string architecture, int version, int assembly)
            => Task.FromResult((true, "abc"));

        public Task<Result<SoftwareUpdateFilesEntity>> ById(string id)
            => Task.FromResult(Result.Success(new SoftwareUpdateFilesEntity { Id = id, Sha256 = "abc" }));

        public Task<Result<SoftwareUpdateFileDownload>> FmuApiUpdateData(
            string os, string architecture, int version, int assembly, long? rangeFrom)
            => Task.FromResult(Result.Success(Download()));

        public Task<Result<SoftwareUpdateFileDownload>> FmuApiUpdateById(string updateId, long? rangeFrom)
            => Task.FromResult(Result.Success(Download()));

        public Task<Result<Stream>> FmuApiUpdateFile(string id) => throw new NotImplementedException();

        private static SoftwareUpdateFileDownload Download() => new()
        {
            Content = new MemoryStream([1, 2, 3]),
            TotalLength = 3,
            From = 0,
            To = 2
        };
    }

    private sealed class FakeInstanceRepository : IInstanceRepository
    {
        public Dictionary<string, InstanceEntity> Store { get; } = new();

        public Task<Result> Update(InstanceEntity instance) => Task.FromResult(Result.Success());

        public Task<Result<InstanceEntity>> ByToken(string token)
            => Task.FromResult(Store.TryGetValue(token, out var entity)
                ? Result.Success(entity)
                : Result.Failure<InstanceEntity>($"Не найден fmu-api с токеном {token}"));

        public Task<Result<PaginatedResponse<InstanceEntity>>> List(
            int pageNumber, int pageSize, InstanceListFilter filter)
            => throw new NotImplementedException();

        public Task<Result<bool>> CreateInstance(InstanceEntity instance) => throw new NotImplementedException();

        public Task<Result<bool>> DeleteInstance(InstanceEntity instance) => throw new NotImplementedException();

        public Task<Result<List<InstanceEntity>>> OfflineInstances(DateTime toDate)
            => throw new NotImplementedException();

        public Task<Result<List<InstanceEntity>>> All() => throw new NotImplementedException();

        public Task<Result<List<InstanceEntity>>> ByGroupIds(IReadOnlyList<string> groupIds)
            => throw new NotImplementedException();

        public Task<Result> ClearGroupLink(string groupId) => throw new NotImplementedException();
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

        public Task<List<InstanceGroupEntity>> All() => throw new NotImplementedException();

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

    private sealed class FakeStatisticsRepository : IMarksCheckStatisticRepository
    {
        public Task<Result> CreateNew(MarkCheckStatisticsEntity statisticsEntity)
            => throw new NotImplementedException();

        public Task<Result> AddRange(List<MarkCheckStatisticsEntity> markCheckStatisticsEntities)
            => Task.FromResult(Result.Success());

        public Task<Result> Delete(string entityId) => throw new NotImplementedException();

        public Task<Result> DeleteByNodeId(string nodeId) => throw new NotImplementedException();

        public Task<Result<List<MarkCheckStatisticsEntity>>> GetByDateRange(DateTime dateFrom, DateTime dateTo)
            => throw new NotImplementedException();
    }

    private sealed class StubParametersService(Parameters parameters) : IParametersService
    {
        public Task<Parameters> Current() => Task.FromResult(parameters);

        public Task<bool> Update(Parameters parameters) => throw new NotImplementedException();
    }

    private sealed class FakeOrganizationRepository : IOrganizationRepository
    {
        public Task<Result> Create(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result<OrganizationEntity>> GetById(string id) => throw new NotImplementedException();

        public Task<Result<OrganizationEntity>> GetByInn(string inn) => throw new NotImplementedException();

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<OrganizationEntity>> List(int pageNumber, int pageSize)
            => throw new NotImplementedException();

        public Task<List<OrganizationEntity>> All() => Task.FromResult(new List<OrganizationEntity>());
    }

    private sealed class FakeApplicationState : IApplicationState
    {
        public void DbStateUpdate(bool isOnline) { }
        public bool DbState() => true;
        public void UpdateNeedRestart(bool need) { }
        public bool NeedRestart() => false;
        public void UpdateTrueApiToken(string inn, string token, DateTime lifeUntil) { }
        public TrueApiToken TrueApiToken(string inn) => new();
        public IReadOnlyList<TrueApiToken> TrueApiTokens() => [];
        public void UpdateXApiKey(string inn, string key, DateTime lifeUntil) { }
        public TrueApiToken XApiKey(string inn) => new();
        public IReadOnlyList<TrueApiToken> XApiKeys() => [];
        public void PostponeXApiKey(string inn, DateTime nextAttempt) { }
        public DateTime? XApiKeyPostponedUntil(string inn) => null;
        public void ClearXApiKeyPostpone(string inn) { }
        public void MarkGisMtPushPending() { }
        public bool GisMtPushPending() { return false; }
        public void ClearGisMtPushPending() { }
    }
}
