using Application.SettingsSchema.Services;
using CSharpFunctionalExtensions;
using Domain.Dto.Responces;
using Domain.Entitys.InstanceGroup;
using Domain.Entitys.Interfaces;
using Domain.Configuration.Options;
using Domain.Entitys.SettingsSchema;
using Domain.Entitys.SettingsSchema.Dto;
using Domain.Entitys.SettingsSchema.Interfaces;

namespace Application.Tests;

public class SettingsSchemaManagerServiceTests
{
    [Fact]
    public void Defaults_контроль_продаж_как_в_FMU_API()
    {
        var sut = CreateSut(new FakeSchemaRepository());

        var defaults = sut.Defaults();

        Assert.True(defaults.SaleControl.CheckMarkingRequiredByEan);
        Assert.False(defaults.SaleControl.RecheckRequestedMarksEnabled);
        Assert.Equal(new TimeOnly(10, 0), defaults.SaleControl.RecheckRequestedMarksTime);
    }

    [Fact]
    public async Task Create_сохраняет_контроль_продаж()
    {
        var schemas = new FakeSchemaRepository();
        var sut = CreateSut(schemas);

        var result = await sut.Create(new SettingsSchemaView
        {
            Id = "s1",
            Name = "Магазины",
            SaleControl = new SaleControlSettings
            {
                CheckMarkingRequiredByEan = false,
                RecheckRequestedMarksEnabled = true,
                RecheckRequestedMarksTime = new TimeOnly(11, 30)
            }
        });

        Assert.True(result.IsSuccess);
        Assert.False(schemas.Store["s1"].SaleControl.CheckMarkingRequiredByEan);
        Assert.True(schemas.Store["s1"].SaleControl.RecheckRequestedMarksEnabled);
        Assert.Equal(new TimeOnly(11, 30), schemas.Store["s1"].SaleControl.RecheckRequestedMarksTime);
    }

    [Fact]
    public async Task List_отдаёт_сохранённый_контроль_продаж()
    {
        var schemas = new FakeSchemaRepository();
        schemas.Store["s1"] = new SettingsSchemaEntity
        {
            Id = "s1",
            Name = "Магазины",
            SaleControl = new SaleControlSettings
            {
                CheckMarkingRequiredByEan = false,
                RecheckRequestedMarksEnabled = true,
                RecheckRequestedMarksTime = new TimeOnly(9, 15)
            }
        };
        var sut = CreateSut(schemas);

        var page = await sut.List(1, 50);
        var view = Assert.Single(page.Content);

        Assert.False(view.SaleControl.CheckMarkingRequiredByEan);
        Assert.True(view.SaleControl.RecheckRequestedMarksEnabled);
        Assert.Equal(new TimeOnly(9, 15), view.SaleControl.RecheckRequestedMarksTime);
    }

    [Fact]
    public void Defaults_индивидуальное_расписание_выключено()
    {
        var sut = CreateSut(new FakeSchemaRepository());

        var defaults = sut.Defaults();

        Assert.False(defaults.UpdateSchedule.IndividualSchedule);
        Assert.Empty(defaults.UpdateSchedule.SchedulerUpdateDownload);
    }

    [Fact]
    public async Task Create_сохраняет_расписание_обновлений()
    {
        var schemas = new FakeSchemaRepository();
        var sut = CreateSut(schemas);

        var result = await sut.Create(new SettingsSchemaView
        {
            Id = "s1",
            Name = "Магазины",
            UpdateSchedule = new UpdateScheduleSettings
            {
                IndividualSchedule = true,
                SchedulerUpdateDownload =
                [
                    new ScheduleTimeInterval
                    {
                        Id = 1,
                        BeginTime = new TimeOnly(21, 0),
                        EndTime = new TimeOnly(23, 59)
                    }
                ]
            }
        });

        Assert.True(result.IsSuccess);
        Assert.True(schemas.Store["s1"].UpdateSchedule.IndividualSchedule);
        var interval = Assert.Single(schemas.Store["s1"].UpdateSchedule.SchedulerUpdateDownload);
        Assert.Equal(new TimeOnly(21, 0), interval.BeginTime);
        Assert.Equal(new TimeOnly(23, 59), interval.EndTime);
    }

    [Fact]
    public async Task List_отдаёт_сохранённое_расписание_обновлений()
    {
        var schemas = new FakeSchemaRepository();
        schemas.Store["s1"] = new SettingsSchemaEntity
        {
            Id = "s1",
            Name = "Магазины",
            UpdateSchedule = new UpdateScheduleSettings
            {
                IndividualSchedule = true,
                SchedulerUpdateDownload =
                [
                    new ScheduleTimeInterval
                    {
                        Id = 1,
                        BeginTime = new TimeOnly(0, 0),
                        EndTime = new TimeOnly(7, 0)
                    }
                ]
            }
        };
        var sut = CreateSut(schemas);

        var page = await sut.List(1, 50);
        var view = Assert.Single(page.Content);

        Assert.True(view.UpdateSchedule.IndividualSchedule);
        var interval = Assert.Single(view.UpdateSchedule.SchedulerUpdateDownload);
        Assert.Equal(new TimeOnly(0, 0), interval.BeginTime);
        Assert.Equal(new TimeOnly(7, 0), interval.EndTime);
    }

    private static SettingsSchemaManagerService CreateSut(FakeSchemaRepository schemas)
        => new(schemas, new UnusedGroupRepository());

    private sealed class FakeSchemaRepository : ISettingsSchemaRepository
    {
        public Dictionary<string, SettingsSchemaEntity> Store { get; } = new();

        public Task<Result> Create(SettingsSchemaEntity entity)
        {
            Store[entity.Id] = entity;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> Update(SettingsSchemaEntity entity)
        {
            Store[entity.Id] = entity;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<SettingsSchemaEntity>> GetById(string id)
            => Task.FromResult(Store.TryGetValue(id, out var entity)
                ? Result.Success(entity)
                : Result.Failure<SettingsSchemaEntity>($"Схема {id} не найдена"));

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<SettingsSchemaEntity>> List(int pageNumber, int pageSize)
            => Task.FromResult(new PaginatedResponse<SettingsSchemaEntity>
            {
                Content = Store.Values,
                CurrentPage = pageNumber,
                PageSize = pageSize,
                TotalCount = Store.Count
            });

        public Task<List<SettingsSchemaEntity>> All() => Task.FromResult(Store.Values.ToList());

        public Task<List<SettingsSchemaEntity>> ByListId(List<string> ids)
            => Task.FromResult(ids.Where(Store.ContainsKey).Select(id => Store[id]).ToList());
    }

    private sealed class UnusedGroupRepository : IInstanceGroupRepository
    {
        public Task<Result> Create(InstanceGroupEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(InstanceGroupEntity entity) => throw new NotImplementedException();

        public Task<Result<InstanceGroupEntity>> GetById(string id) => throw new NotImplementedException();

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
}
