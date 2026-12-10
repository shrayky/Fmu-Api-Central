using Application.Tests.Fakes;
using Application.Vetis;
using Domain.Configuration.Options;
using Domain.Entitys.Organization;
using Domain.Vetis;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public class VetisIncomingQueryServiceTests
{
    [Fact]
    public async Task List_подставляет_названия_организации_и_площадки()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 10);
        world.AddDocument("d2", "o1", "e2", sortAt: 9);
        world.Incoming.Store["d1"].QuenchedBy = "Автогашение";
        world.Incoming.Store["d1"].QuenchedAt = "2026-10-30T12:00:00+07:00";

        var page = (await world.Sut.ListAsync("", "", "", 0, 10)).Value;

        var first = page.Rows.Single(item => item.Id == "d1");
        Assert.Equal("2026-10-29T06:15:00+07:00", first.ReceivedAt);
        Assert.Equal("Автогашение", first.QuenchedBy);
        Assert.Equal("2026-10-30T12:00:00+07:00", first.QuenchedAt);
        Assert.Equal("Колбасный дворик", first.OrganizationName);
        Assert.Equal("Металлургов, 32", first.EnterpriseName);
        Assert.Equal("Магазин-2", page.Rows.Single(item => item.Id == "d2").EnterpriseName);
    }

    [Fact]
    public async Task List_отдаёт_страницу_и_признак_продолжения()
    {
        var world = new World();
        for (var index = 0; index < 5; index++)
            world.AddDocument("d" + index, "o1", "e1", sortAt: 100 - index);

        var first = (await world.Sut.ListAsync("", "", "", 0, 2)).Value;
        var last = (await world.Sut.ListAsync("", "", "", 4, 2)).Value;

        Assert.Equal(["d0", "d1"], first.Rows.Select(item => item.Id));
        Assert.True(first.HasMore);
        Assert.Equal(0, first.Skip);
        Assert.Equal(["d4"], last.Rows.Select(item => item.Id));
        Assert.False(last.HasMore);
        Assert.Equal(4, last.Skip);
    }

    [Fact]
    public async Task List_фильтрует_по_организации_площадке_и_статусу()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 3, status: VetisIncomingStatus.Accepted);
        world.AddDocument("d2", "o1", "e2", sortAt: 2, status: VetisIncomingStatus.Accepted);
        world.AddDocument("d3", "o2", "e9", sortAt: 1, status: VetisIncomingStatus.Rejected);

        Assert.Equal(["d1", "d2"], (await world.Sut.ListAsync("o1", "", "", 0, 10)).Value.Rows.Select(item => item.Id));
        Assert.Equal(["d2"], (await world.Sut.ListAsync("o1", "e2", "", 0, 10)).Value.Rows.Select(item => item.Id));
        Assert.Equal(["d3"], (await world.Sut.ListAsync("", "", VetisIncomingStatus.Rejected, 0, 10)).Value.Rows.Select(item => item.Id));
    }

    [Fact]
    public async Task List_находит_документ_по_uuid_ВСД_независимо_от_статуса()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 2, status: VetisIncomingStatus.Accepted);
        world.AddDocument("d2", "o1", "e1", sortAt: 1, status: VetisIncomingStatus.NotAccepted);
        world.Incoming.Store["d1"].Vsds[0].Uuid = "426307f6-395a-4f0f-a806-baa505bedd6d";

        var page = (await world.Sut.ListAsync(
            "o2",
            "e9",
            VetisIncomingStatus.NotAccepted,
            0,
            10,
            "426307F6-395A-4F0F-A806-BAA505BEDD6D")).Value;

        Assert.Equal("d1", Assert.Single(page.Rows).Id);
    }

    [Fact]
    public async Task List_игнорирует_неизвестный_статус()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 1);

        var page = (await world.Sut.ListAsync("", "", "что-то", 0, 10)).Value;

        Assert.Single(page.Rows);
    }

    [Fact]
    public async Task List_ограничивает_размер_страницы()
    {
        var world = new World();
        for (var index = 0; index < 250; index++)
            world.AddDocument("d" + index, "o1", "e1", sortAt: index);

        var huge = (await world.Sut.ListAsync("", "", "", 0, 100000)).Value;
        var empty = (await world.Sut.ListAsync("", "", "", 0, 0)).Value;

        Assert.Equal(200, huge.Rows.Count);
        Assert.Equal(50, empty.Rows.Count);
        Assert.Equal(0, (await world.Sut.ListAsync("", "", "", -5, 1)).Value.Skip);
    }

    [Fact]
    public async Task Get_отдаёт_документ_с_ВСД_и_исходным_xml()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 1);

        var view = (await world.Sut.GetAsync("d1")).Value;

        var vsd = Assert.Single(view.Vsds);
        Assert.Equal("v-d1", vsd.Uuid);
        Assert.Equal("Колбаса", vsd.ProductName);
        Assert.Equal("<vetDocument/>", vsd.RawXml);
        Assert.Equal("", vsd.Transport);
        Assert.Equal("Колбасный дворик", view.OrganizationName);
    }

    [Fact]
    public async Task Get_показывает_срок_годности_ВСД_и_самый_ранний_в_документе()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 1);
        world.Incoming.Store["d1"].Vsds =
        [
            new VetisIncomingVsd
            {
                Uuid = "late",
                RawXml = """<expiryDate><firstDate><year>2026</year><month>11</month><day>20</day></firstDate></expiryDate>"""
            },
            new VetisIncomingVsd
            {
                Uuid = "early",
                RawXml = """<expiryDate><firstDate><year>2026</year><month>5</month><day>2</day></firstDate></expiryDate>"""
            },
            new VetisIncomingVsd
            {
                Uuid = "text",
                RawXml = """<expiryDate><informalDate>до вскрытия</informalDate></expiryDate>"""
            }
        ];

        var view = (await world.Sut.GetAsync("d1")).Value;

        Assert.Equal("20.11.2026", view.Vsds.Single(item => item.Uuid == "late").ExpiryDate);
        Assert.Equal("02.05.2026", view.Vsds.Single(item => item.Uuid == "early").ExpiryDate);
        Assert.Equal("до вскрытия", view.Vsds.Single(item => item.Uuid == "text").ExpiryDate);
        Assert.Equal("02.05.2026", view.ExpiryDate);
    }

    [Fact]
    public async Task Get_помечает_истёкший_срок_и_не_трогает_текст()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 1);
        world.Incoming.Store["d1"].Vsds =
        [
            new VetisIncomingVsd
            {
                Uuid = "old",
                RawXml = """<expiryDate><firstDate><year>2000</year><month>1</month><day>1</day></firstDate></expiryDate>"""
            },
            new VetisIncomingVsd
            {
                Uuid = "far",
                RawXml = """<expiryDate><firstDate><year>2999</year><month>1</month><day>1</day></firstDate></expiryDate>"""
            },
            new VetisIncomingVsd
            {
                Uuid = "text",
                RawXml = """<expiryDate><informalDate>до вскрытия</informalDate></expiryDate>"""
            }
        ];

        var view = (await world.Sut.GetAsync("d1")).Value;

        Assert.True(view.Vsds.Single(item => item.Uuid == "old").ExpiryExpired);
        Assert.False(view.Vsds.Single(item => item.Uuid == "far").ExpiryExpired);
        Assert.False(view.Vsds.Single(item => item.Uuid == "text").ExpiryExpired);
        Assert.Equal("01.01.2000", view.ExpiryDate);
        Assert.True(view.ExpiryExpired);
    }

    [Fact]
    public async Task Get_неизвестного_документа_возвращает_ошибку()
    {
        var result = await new World().Sut.GetAsync("нет");

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task Filters_отдают_все_доступные_организации_и_их_площадки()
    {
        var world = new World();
        world.Organizations.Store["o3"] = new OrganizationEntity
        {
            Id = "o3",
            Name = "Без Ветис",
            VetisSettings = new OrganizationVetisSettings { Enable = false }
        };

        var filters = await world.Sut.FiltersAsync();

        Assert.Equal(["o1", "o3"], filters.Select(item => item.Id));
        var organization = filters[0];
        Assert.Equal(["Металлургов, 32", "Магазин-2"], organization.Enterprises.Select(item => item.Name));
        Assert.Empty(filters[1].Enterprises);
    }

    [Fact]
    public async Task Filters_не_ждут_подсчёт_непринятых()
    {
        var world = PendingDocuments();

        var organization = Assert.Single(await world.Sut.FiltersAsync());

        Assert.Equal(0, organization.NotAcceptedCount);
        Assert.All(organization.Enterprises, item => Assert.Equal(0, item.NotAcceptedCount));
    }

    [Fact]
    public async Task NotAcceptedCounts_отдаёт_ошибку_базы_а_не_нули()
    {
        var world = PendingDocuments();
        world.Incoming.NotAcceptedError = "CouchDB недоступна";

        var result = await world.Sut.NotAcceptedCountsAsync();

        Assert.True(result.IsFailure);
        Assert.Equal("CouchDB недоступна", result.Error);
    }

    [Fact]
    public async Task NotAcceptedCounts_считают_непринятые_документы_по_площадкам()
    {
        var world = PendingDocuments();

        var organization = Assert.Single((await world.Sut.NotAcceptedCountsAsync()).Value);

        Assert.Equal(3, organization.NotAcceptedCount);
        Assert.Equal(2, organization.Enterprises.Single(item => item.Guid == "e1").NotAcceptedCount);
        Assert.Equal(1, organization.Enterprises.Single(item => item.Guid == "e2").NotAcceptedCount);
    }

    [Fact]
    public async Task List_подставляет_имя_точки_и_признак_закрытой()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 2);
        world.Incoming.Store["d1"].SalePointUid = "p1";
        world.AddDocument("d2", "o1", "e1", sortAt: 1);
        world.Incoming.Store["d2"].SalePointUid = "p2";

        var page = (await world.Sut.ListAsync("o1", "", "", 0, 10)).Value;

        var first = page.Rows.Single(item => item.Id == "d1");
        Assert.Equal("Склад", first.SalePointName);
        Assert.False(first.SalePointClosed);
        var second = page.Rows.Single(item => item.Id == "d2");
        Assert.Equal("Старый", second.SalePointName);
        Assert.True(second.SalePointClosed);
    }

    [Fact]
    public async Task List_отбирает_по_точке_и_без_точки()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 3);
        world.Incoming.Store["d1"].SalePointUid = "p1";
        world.AddDocument("d2", "o1", "e1", sortAt: 2);
        world.Incoming.Store["d2"].SalePointUid = "p2";
        world.AddDocument("d3", "o1", "e1", sortAt: 1);

        var byPoint = (await world.Sut.ListAsync("o1", "", "", 0, 10, salePoint: "p1")).Value;
        var without = (await world.Sut.ListAsync("o1", "", "", 0, 10, salePoint: "none")).Value;

        Assert.Equal(["d1"], byPoint.Rows.Select(item => item.Id));
        Assert.Equal(["d3"], without.Rows.Select(item => item.Id));
    }

    [Fact]
    public async Task Отбор_точки_без_организации_даёт_ошибку()
    {
        var world = new World();

        var result = await world.Sut.ListAsync("", "", "", 0, 10, salePoint: "p1");

        Assert.True(result.IsFailure);
        Assert.Equal("Выберите организацию для отбора по торговой точке", result.Error);
    }

    [Fact]
    public async Task List_по_guid_учитывает_отбор_точки()
    {
        var world = new World();
        const string uuid = "426307f6-395a-4f0f-a806-baa505bedd6d";
        world.AddDocument("d1", "o1", "e1", sortAt: 3, status: VetisIncomingStatus.Accepted);
        world.Incoming.Store["d1"].SalePointUid = "p1";
        world.Incoming.Store["d1"].Vsds[0].Uuid = uuid;
        world.AddDocument("d2", "o1", "e1", sortAt: 2, status: VetisIncomingStatus.Accepted);
        world.Incoming.Store["d2"].SalePointUid = "p2";
        world.Incoming.Store["d2"].Vsds[0].Uuid = uuid;
        world.AddDocument("d3", "o1", "e1", sortAt: 1, status: VetisIncomingStatus.Accepted);
        world.Incoming.Store["d3"].Vsds[0].Uuid = uuid;

        var byPoint = (await world.Sut.ListAsync(
            "o1", "e1", VetisIncomingStatus.NotAccepted, 0, 10, vsdUuid: uuid, salePoint: "p1")).Value;
        var without = (await world.Sut.ListAsync(
            "o1", "", VetisIncomingStatus.NotAccepted, 0, 10, vsdUuid: uuid, salePoint: "none")).Value;

        Assert.Equal(["d1"], byPoint.Rows.Select(item => item.Id));
        Assert.Equal(["d3"], without.Rows.Select(item => item.Id));
    }

    [Fact]
    public async Task Get_отдаёт_только_открытые_точки()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 1);
        world.Incoming.Store["d1"].SalePointUid = "p1";

        var view = (await world.Sut.GetAsync("d1")).Value;

        var point = Assert.Single(view.SalePoints);
        Assert.Equal("p1", point.Uid);
    }

    private static World PendingDocuments()
    {
        var world = new World();
        world.AddDocument("d1", "o1", "e1", sortAt: 3, status: VetisIncomingStatus.NotAccepted);
        world.AddDocument("d2", "o1", "e1", sortAt: 2, status: VetisIncomingStatus.NotAccepted);
        world.AddDocument("d3", "o1", "e1", sortAt: 1, status: VetisIncomingStatus.Partial);
        world.AddDocument("d4", "o1", "e2", sortAt: 1, status: VetisIncomingStatus.NotAccepted);
        return world;
    }

    private sealed class World
    {
        public World()
        {
            Organizations.Store["o1"] = new OrganizationEntity
            {
                Id = "o1",
                Name = "Колбасный дворик",
                VetisSettings = new OrganizationVetisSettings
                {
                    Enable = true,
                    Enterprises =
                    [
                        new OrganizationEnterprise { Guid = "e1", Name = "Колбасный дворик", Presentation = "Металлургов, 32", Participates = true },
                        new OrganizationEnterprise { Guid = "e2", Name = "Магазин-2", Participates = true }
                    ]
                },
                SalePoints =
                [
                    new SalePoint { Uid = "p1", Name = "Склад", Address = "Металлургов, 32" },
                    new SalePoint { Uid = "p2", Name = "Старый", Address = "Ленина, 1", Closed = true }
                ]
            };
            Sut = new VetisIncomingQueryService(Incoming, Organizations);
        }

        public MemoryOrganizationRepository Organizations { get; } = new();

        public MemoryVetisIncoming Incoming { get; } = new();

        public VetisIncomingQueryService Sut { get; }

        public void AddDocument(string id, string organizationId, string enterpriseGuid, long sortAt, string status = VetisIncomingStatus.NotAccepted)
        {
            Incoming.Store[id] = new VetisIncomingDocumentEntity
            {
                Id = id,
                OrganizationId = organizationId,
                EnterpriseGuid = enterpriseGuid,
                Number = "ТТН-" + id,
                Status = status,
                SortAt = sortAt,
                ReceivedAt = "2026-10-29T06:15:00+07:00",
                VsdCount = 1,
                Vsds = [new VetisIncomingVsd { Uuid = "v-" + id, ProductName = "Колбаса", RawXml = "<vetDocument/>" }]
            };
        }
    }
}

public class VetisApplicationServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task List_отдаёт_строки_с_названиями_и_признаком_ответа_но_без_xml()
    {
        var world = new World();
        world.Add("a1", createdAt: 10, organizationId: "o1", enterpriseGuid: "e1", responseXml: "<r/>");
        world.Add("a2", createdAt: 5, organizationId: "o1", enterpriseGuid: "", responseXml: "");

        var page = (await world.Sut.ListAsync("", "", 0, 10)).Value;

        Assert.Equal(["a1", "a2"], page.Rows.Select(item => item.Id));
        Assert.Equal("Колбасный дворик", page.Rows[0].OrganizationName);
        Assert.Equal("Металлургов, 32", page.Rows[0].EnterpriseName);
        Assert.Equal("", page.Rows[1].EnterpriseName);
        Assert.True(page.Rows[0].HasResponse);
        Assert.False(page.Rows[1].HasResponse);
    }

    [Fact]
    public async Task List_фильтрует_и_листает()
    {
        var world = new World();
        world.Add("a1", createdAt: 3, organizationId: "o1", enterpriseGuid: "e1");
        world.Add("a2", createdAt: 2, organizationId: "o1", enterpriseGuid: "e1");
        world.Add("a3", createdAt: 1, organizationId: "o2", enterpriseGuid: "e9");

        var first = (await world.Sut.ListAsync("o1", "", 0, 1)).Value;
        var onlyOther = (await world.Sut.ListAsync("o2", "e9", 0, 10)).Value;

        Assert.Equal(["a1"], first.Rows.Select(item => item.Id));
        Assert.True(first.HasMore);
        Assert.Equal(["a3"], onlyOther.Rows.Select(item => item.Id));
        Assert.False(onlyOther.HasMore);
    }

    [Fact]
    public async Task Get_отдаёт_запрос_и_ответ_с_отступами()
    {
        var world = new World();
        world.Add("a1", createdAt: 1, organizationId: "o1", enterpriseGuid: "e1", requestXml: "<a><b>1</b></a>", responseXml: "<x><y/></x>");

        var view = (await world.Sut.GetAsync("a1")).Value;

        Assert.Contains("\n", view.RequestXml);
        Assert.Contains("<b>1</b>", view.RequestXml);
        Assert.Contains("\n", view.ResponseXml);
    }

    [Fact]
    public async Task Get_неизвестной_заявки_возвращает_ошибку()
    {
        Assert.True((await new World().Sut.GetAsync("нет")).IsFailure);
    }

    private sealed class World
    {
        public World()
        {
            Organizations.Store["o1"] = new OrganizationEntity
            {
                Id = "o1",
                Name = "Колбасный дворик",
                VetisSettings = new OrganizationVetisSettings
                {
                    Enterprises = [new OrganizationEnterprise { Guid = "e1", Name = "Склад", Presentation = "Металлургов, 32" }]
                }
            };
            Sut = new VetisApplicationService(Applications, Organizations);
        }

        public MemoryOrganizationRepository Organizations { get; } = new();

        public MemoryVetisApplications Applications { get; } = new();

        public VetisApplicationService Sut { get; }

        public void Add(
            string id,
            long createdAt,
            string organizationId,
            string enterpriseGuid,
            string requestXml = "<request/>",
            string responseXml = "")
        {
            Applications.Store[id] = new VetisApplicationEntity
            {
                Id = id,
                CreatedAt = createdAt,
                OrganizationId = organizationId,
                EnterpriseGuid = enterpriseGuid,
                RequestXml = requestXml,
                ResponseXml = responseXml,
                HasResponse = responseXml.Length > 0,
                Operation = "GetVetDocumentChangesList"
            };
        }
    }
}

public class VetisApplicationCleanupServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Clean_удаляет_выполненные_старше_суток_и_оставляет_свежие()
    {
        var world = new World();
        world.Add("old", completed: true, age: TimeSpan.FromHours(25));
        world.Add("fresh", completed: true, age: TimeSpan.FromHours(23));

        var deleted = await world.Sut.CleanAsync(CancellationToken.None);

        Assert.Equal(1, deleted);
        Assert.Equal(["fresh"], world.Applications.Store.Keys);
    }

    [Fact]
    public async Task Clean_неудачные_заявки_живут_дольше()
    {
        var world = new World();
        world.Add("failed-3d", completed: false, age: TimeSpan.FromDays(3));
        world.Add("failed-8d", completed: false, age: TimeSpan.FromDays(8));

        await world.Sut.CleanAsync(CancellationToken.None);

        Assert.Equal(["failed-3d"], world.Applications.Store.Keys);
    }

    [Fact]
    public async Task Clean_берёт_сроки_из_настроек_сервера()
    {
        var world = new World();
        world.Parameters.Value.VetisSettings.ApplicationRetentionDays = 3;
        world.Parameters.Value.VetisSettings.FailedApplicationRetentionDays = 10;
        world.Add("ok-2d", completed: true, age: TimeSpan.FromDays(2));
        world.Add("ok-4d", completed: true, age: TimeSpan.FromDays(4));
        world.Add("bad-8d", completed: false, age: TimeSpan.FromDays(8));

        await world.Sut.CleanAsync(CancellationToken.None);

        Assert.Equal(["bad-8d", "ok-2d"], world.Applications.Store.Keys.OrderBy(item => item));
    }

    [Fact]
    public async Task Clean_удаляет_пачками_пока_есть_устаревшие()
    {
        var world = new World();
        for (var index = 0; index < 450; index++)
            world.Add("old" + index, completed: true, age: TimeSpan.FromDays(2));

        var deleted = await world.Sut.CleanAsync(CancellationToken.None);

        Assert.Equal(450, deleted);
        Assert.Empty(world.Applications.Store);
    }

    [Fact]
    public async Task Clean_работает_и_при_выключенной_интеграции()
    {
        var world = new World(enable: false);
        world.Add("old", completed: true, age: TimeSpan.FromDays(2));

        await world.Sut.CleanAsync(CancellationToken.None);

        Assert.Empty(world.Applications.Store);
    }

    private sealed class World
    {
        public World(bool enable = true)
        {
            Parameters = new MemoryVetisParameters(enable);
            Sut = new VetisApplicationCleanupService(
                Applications,
                Parameters,
                NullLogger<VetisApplicationCleanupService>.Instance,
                new FixedClock(Now));
        }

        public MemoryVetisParameters Parameters { get; }

        public MemoryVetisApplications Applications { get; } = new();

        public VetisApplicationCleanupService Sut { get; }

        public void Add(string id, bool completed, TimeSpan age)
        {
            Applications.Store[id] = new VetisApplicationEntity
            {
                Id = id,
                Completed = completed,
                CreatedAt = (Now - age).ToUnixTimeSeconds()
            };
        }
    }
}
