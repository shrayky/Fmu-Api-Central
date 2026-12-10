using Application.GisMt.Services;
using CSharpFunctionalExtensions;
using Domain.Authentication;
using Domain.Dto.Responces;
using Domain.Entitys.Organization;
using Domain.Entitys.Organization.Interfaces;
using Domain.GisMt.Models;

namespace Application.Tests;

/// <summary>
/// Отбор раздела «ГИС МТ» собирается из карточек организаций: в список попадают все доступные
/// учётке фирмы, включая выключенные, их товарные группы идут вместе с ними.
/// </summary>
public class GisMtFilterServiceTests
{
    [Fact]
    public async Task Без_включённого_TrueApi_и_без_групп_организация_остаётся_в_отборе()
    {
        var sut = new GisMtFilterService(new FakeOrganizationRepository(
            Organization("7701", "Работает", enable: true),
            Organization("7702", "Выключена", enable: false)));

        var filters = await sut.Filters();

        Assert.Equal(["7701", "7702"], filters.Select(item => item.Inn));
    }

    [Fact]
    public async Task Чужая_организация_в_отбор_не_попадает()
    {
        var visible = Organization("7701", "Своя", enable: false);
        var hidden = Organization("7704", "Чужая", enable: true);
        var sut = new GisMtFilterService(
            new FakeOrganizationRepository(visible, hidden),
            new FixedVisibility(VisibilityScope.From([visible.Id], [])));

        var filters = await sut.Filters();

        Assert.Equal(["7701"], filters.Select(item => item.Inn));
    }

    [Fact]
    public async Task Выключенная_организация_с_подключёнными_группами_остаётся_в_отборе()
    {
        var disabled = Organization("7703", "Работала раньше", enable: false);
        disabled.GisMtProductGroups =
        [
            new GisMtConnectedProductGroup { Code = 8, Name = "milk", GroupName = "Молочная продукция" }
        ];
        var sut = new GisMtFilterService(new FakeOrganizationRepository(disabled));

        var filters = await sut.Filters();

        Assert.Equal(["7703"], filters.Select(item => item.Inn));
    }

    [Fact]
    public async Task Организация_отбора_несёт_название_и_товарные_группы()
    {
        var organization = Organization("7701", "Большаков С.А.", enable: true);
        organization.GisMtProductGroups =
        [
            new GisMtConnectedProductGroup { Code = 8, Name = "milk", GroupName = "Молочная продукция" }
        ];

        var filters = await new GisMtFilterService(new FakeOrganizationRepository(organization)).Filters();

        var item = Assert.Single(filters);
        Assert.Equal("Большаков С.А.", item.Name);
        var group = Assert.Single(item.ProductGroups);
        Assert.Equal("milk", group.Name);
        Assert.Equal("Молочная продукция", group.GroupName);
    }

    [Fact]
    public async Task Организация_без_ИНН_в_отбор_не_попадает()
    {
        var sut = new GisMtFilterService(new FakeOrganizationRepository(
            Organization("  ", "Без ИНН", enable: true),
            Organization("7702", "С ИНН", enable: true)));

        var filters = await sut.Filters();

        Assert.Equal(["7702"], filters.Select(item => item.Inn));
    }

    [Fact]
    public async Task Организации_без_подключённых_групп_остаются_в_отборе_с_пустым_списком()
    {
        var organization = Organization("7701", "Без групп", enable: true);
        organization.GisMtProductGroups = null!;

        var filters = await new GisMtFilterService(new FakeOrganizationRepository(organization)).Filters();

        Assert.Empty(Assert.Single(filters).ProductGroups);
    }

    private static OrganizationEntity Organization(string inn, string name, bool enable) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Inn = inn,
        Name = name,
        TrueApiIntegrationSettings = new TrueApiIntegrationSettings { Enable = enable },
        GisMtProductGroups = []
    };

    private sealed class FakeOrganizationRepository(params OrganizationEntity[] organizations) : IOrganizationRepository
    {
        public Task<Result> Create(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result<OrganizationEntity>> GetById(string id) => throw new NotImplementedException();

        public Task<Result<OrganizationEntity>> GetByInn(string inn) => throw new NotImplementedException();

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<OrganizationEntity>> List(int pageNumber, int pageSize) =>
            throw new NotImplementedException();

        public Task<List<OrganizationEntity>> All() => Task.FromResult(organizations.ToList());
    }
}
