using Application.GisMt.Services;
using CSharpFunctionalExtensions;
using Domain.Entitys.Organization;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Domain.GisMt.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public class GisMtModSyncTests
{
    /// <summary>
    /// Новый ФИАС проверяется и добавляется по каждой группе. Уже заведённый, закрытая точка,
    /// пустой ФИАС и повтор того же адреса запросов не создают.
    /// </summary>
    [Fact]
    public async Task Sync_добавляет_только_новый_фиас()
    {
        var organization = Organization();
        var client = new FakeManufactureClient();
        client.Existing[8] = ["fias-old"];
        var sut = CreateSut(organization, client);

        var result = await sut.Sync(organization);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Added);
        Assert.Equal(1, result.Value.Skipped);
        Assert.Empty(result.Value.Errors);

        Assert.Equal(["fias-new"], client.AddressCalls);
        Assert.Equal([(8, "fias-new")], client.AddCalls);
        Assert.Equal(["address", "add"], client.Order);
    }

    /// <summary>
    /// ФИАС со второй страницы списка уже есть: без дочитывания он ушёл бы в добавление повторно.
    /// Удалённая запись списком не считается.
    /// </summary>
    [Fact]
    public async Task Sync_дочитывает_страницы_и_не_считает_удалённый_фиас()
    {
        var organization = Organization();
        organization.SalePoints = [new SalePoint { FiasId = "fias-old" }, new SalePoint { FiasId = "fias-gone" }];
        var client = new FakeManufactureClient();
        client.Pages[8] =
        [
            """{"result":[{"fiasId":"fias-gone","isDeleted":true}],"last":false}""",
            """{"result":[{"fiasId":"FIAS-OLD","isDeleted":false}],"last":true}"""
        ];
        var sut = CreateSut(organization, client);

        var result = await sut.Sync(organization);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.Skipped);
        Assert.Equal([(8, "fias-gone")], client.AddCalls);
        Assert.Equal([(8, 0), (8, 1)], client.SearchCalls);
    }

    /// <summary>
    /// Отказ проверки адреса не доходит до добавления. Следующий ФИАС той же группы всё равно добавляется.
    /// В отчёт идёт короткий текст, тело ответа остаётся только в журнале.
    /// </summary>
    [Fact]
    public async Task Sync_ошибка_адреса_не_добавляет_фиас()
    {
        var organization = Organization();
        organization.SalePoints = [new SalePoint { FiasId = "fias-bad" }, new SalePoint { FiasId = "fias-ok" }];
        var client = new FakeManufactureClient();
        client.AddressErrors["fias-bad"] =
            "https://markirovka.crpt.ru/bff-elk/v1/address-data/address/fias?fiasId=fias-bad вернул 404: {\"secret\":\"body\"}";
        var requests = new StubGisMtRequestRepository();
        var sut = CreateSut(organization, client, requests);

        var result = await sut.Sync(organization);

        Assert.True(result.IsSuccess);
        Assert.Equal([(8, "fias-ok")], client.AddCalls);
        var error = Assert.Single(result.Value.Errors);
        Assert.Contains("Группа 8", error);
        Assert.Contains("fias-bad", error);
        Assert.Contains("вернул 404", error);
        Assert.DoesNotContain("secret", error);

        var address = Assert.Single(requests.Records, record => record.Method == "address/fias" && record.Parameters.Contains("fias-bad"));
        Assert.False(address.Completed);
        Assert.Equal("{\"secret\":\"body\"}", address.ResponseBody);
        Assert.DoesNotContain("token", address.RequestBody);
        Assert.DoesNotContain("token", address.Parameters);
    }

    /// <summary>
    /// Сбой списка одной группы не мешает добавить ФИАС в другую.
    /// </summary>
    [Fact]
    public async Task Sync_ошибка_списка_не_останавливает_другую_группу()
    {
        var organization = Organization();
        organization.GisMtProductGroups.Add(new GisMtConnectedProductGroup { Code = 15, Name = "water" });
        organization.SalePoints = [new SalePoint { FiasId = "fias-new" }];
        var client = new FakeManufactureClient();
        client.SearchErrors[8] = "https://markirovka.crpt.ru/bff-elk/v1/manufacture/search?productGroupId=8 вернул 500: {\"error\":\"boom\"}";
        var sut = CreateSut(organization, client);

        var result = await sut.Sync(organization);

        Assert.True(result.IsSuccess);
        Assert.Equal([(15, "fias-new")], client.AddCalls);
        var error = Assert.Single(result.Value.Errors);
        Assert.Contains("Группа 8", error);
        Assert.Contains("вернул 500", error);
        Assert.DoesNotContain("boom", error);
    }

    /// <summary>
    /// Успешные вызовы пишутся в журнал ГИС МТ: у добавления тело запроса — JSON, токена в записи нет.
    /// </summary>
    [Fact]
    public async Task Sync_пишет_журнал_вызовов()
    {
        var organization = Organization();
        organization.SalePoints = [new SalePoint { FiasId = "fias-new" }];
        var client = new FakeManufactureClient();
        client.SearchBodies[8] = """{"result":[],"total":0,"last":true}""";
        client.AddressBodies["fias-new"] = """{"fiasId":"fias-new"}""";
        client.AddBodies[(8, "fias-new")] = """{"id":1}""";
        var requests = new StubGisMtRequestRepository();
        var sut = CreateSut(organization, client, requests);

        var result = await sut.Sync(organization);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, requests.Records.Count);

        var search = requests.Records[0];
        Assert.Equal("manufacture/search", search.Method);
        Assert.Equal("productGroupId=8", search.Parameters);
        Assert.Equal(organization.Inn, search.OrganizationId);
        Assert.True(search.Completed);
        Assert.Equal("", search.RequestBody);
        Assert.Equal(client.SearchBodies[8], search.ResponseBody);

        var address = requests.Records[1];
        Assert.Equal("address/fias", address.Method);
        Assert.Equal("productGroupId=8; fiasId=fias-new", address.Parameters);
        Assert.Equal("", address.RequestBody);
        Assert.Equal("""{"fiasId":"fias-new"}""", address.ResponseBody);

        var add = requests.Records[2];
        Assert.Equal("manufacture/add", add.Method);
        Assert.Equal("productGroupId=8; fiasId=fias-new", add.Parameters);
        Assert.Equal("""{"productGroupId":8,"fiasId":"fias-new"}""", add.RequestBody);
        Assert.Equal("""{"id":1}""", add.ResponseBody);
        Assert.DoesNotContain("token", add.RequestBody);
    }

    /// <summary>
    /// Без токена сайт не вызывается. В журнале одна строка mods: иначе нажатие кнопки не видно.
    /// </summary>
    [Fact]
    public async Task Sync_без_токена_пишет_журнал_и_не_вызывает_сайт()
    {
        var organization = Organization();
        var client = new FakeManufactureClient();
        var requests = new StubGisMtRequestRepository();
        var state = new StubApplicationState();
        var sut = new GisMtModSyncService(client, state, requests, NullLogger<GisMtModSyncService>.Instance);

        var result = await sut.Sync(organization);

        Assert.True(result.IsFailure);
        Assert.Contains("токен", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(client.SearchCalls);
        var entry = Assert.Single(requests.Records);
        Assert.Equal("mods", entry.Method);
        Assert.False(entry.Completed);
        Assert.Equal(result.Error, entry.Error);
        Assert.Equal("", entry.ResponseBody);
    }

    /// <summary>
    /// Нет групп или ФИАС — тот же отказ до запросов к сайту.
    /// </summary>
    [Fact]
    public async Task Sync_без_групп_или_фиас_возвращает_отказ()
    {
        var noGroups = Organization();
        noGroups.GisMtProductGroups = [];
        var client = new FakeManufactureClient();
        var withoutGroups = await CreateSut(noGroups, client).Sync(noGroups);

        Assert.True(withoutGroups.IsFailure);
        Assert.Contains("товарн", withoutGroups.Error, StringComparison.OrdinalIgnoreCase);

        var noFias = Organization();
        noFias.SalePoints = [new SalePoint { FiasId = "x", Closed = true }];
        var withoutFias = await CreateSut(noFias, client).Sync(noFias);

        Assert.True(withoutFias.IsFailure);
        Assert.Contains("ФИАС", withoutFias.Error);
        Assert.Empty(client.SearchCalls);
    }

    private static GisMtModSyncService CreateSut(
        OrganizationEntity organization,
        FakeManufactureClient client,
        StubGisMtRequestRepository? requests = null)
    {
        var state = new StubApplicationState();
        state.Tokens[organization.Inn] = "token";
        return new GisMtModSyncService(
            client,
            state,
            requests ?? new StubGisMtRequestRepository(),
            NullLogger<GisMtModSyncService>.Instance);
    }

    private static OrganizationEntity Organization() => new()
    {
        Id = "o1",
        Name = "Орг",
        Inn = "1234567890",
        GisMtProductGroups = [new GisMtConnectedProductGroup { Code = 8, Name = "milk", GroupName = "Молочная продукция" }],
        SalePoints =
        [
            new SalePoint { FiasId = " fias-old " },
            new SalePoint { FiasId = "fias-new" },
            new SalePoint { FiasId = "fias-new" },
            new SalePoint { FiasId = "fias-closed", Closed = true },
            new SalePoint { FiasId = "  " }
        ]
    };

    private sealed class FakeManufactureClient : ICrptManufactureClient
    {
        public Dictionary<int, List<string>> Existing { get; } = [];

        public Dictionary<int, List<string>> Pages { get; } = [];

        public Dictionary<int, string> SearchBodies { get; } = [];

        public Dictionary<int, string> SearchErrors { get; } = [];

        public Dictionary<string, string> AddressErrors { get; } = [];

        public Dictionary<string, string> AddressBodies { get; } = [];

        public Dictionary<(int Group, string Fias), string> AddBodies { get; } = [];

        public List<(int Group, int Page)> SearchCalls { get; } = [];

        public List<string> AddressCalls { get; } = [];

        public List<(int Group, string Fias)> AddCalls { get; } = [];

        public List<string> Order { get; } = [];

        public Task<Result<string>> Search(string token, int productGroupId, int page, CancellationToken cancellationToken)
        {
            SearchCalls.Add((productGroupId, page));
            if (SearchErrors.TryGetValue(productGroupId, out var error))
                return Task.FromResult(Result.Failure<string>(error));

            if (SearchBodies.TryGetValue(productGroupId, out var forced) && page == 0)
                return Task.FromResult(Result.Success(forced));

            if (Pages.TryGetValue(productGroupId, out var pages))
            {
                var body = page < pages.Count ? pages[page] : """{"result":[],"last":true}""";
                return Task.FromResult(Result.Success(body));
            }

            Existing.TryGetValue(productGroupId, out var fias);
            var items = (fias ?? [])
                .Select(id => $$"""{"fiasId":"{{id}}","isDeleted":false}""")
                .ToList();
            return Task.FromResult(Result.Success($$"""{"result":[{{string.Join(',', items)}}],"last":true}"""));
        }

        public Task<Result<string>> Address(string token, string fiasId, CancellationToken cancellationToken)
        {
            AddressCalls.Add(fiasId);
            Order.Add("address");
            if (AddressErrors.TryGetValue(fiasId, out var error))
                return Task.FromResult(Result.Failure<string>(error));

            AddressBodies.TryGetValue(fiasId, out var body);
            return Task.FromResult(Result.Success(body ?? "{}"));
        }

        public Task<Result<string>> Add(string token, int productGroupId, string fiasId, CancellationToken cancellationToken)
        {
            AddCalls.Add((productGroupId, fiasId));
            Order.Add("add");
            AddBodies.TryGetValue((productGroupId, fiasId), out var body);
            return Task.FromResult(Result.Success(body ?? "{}"));
        }
    }
}
