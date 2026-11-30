using Application.GisMt.Services;
using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Dto.Responces;
using Domain.Entitys.Organization;
using Domain.Entitys.Organization.Interfaces;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Domain.TrueApiIntegration;

namespace Application.Tests;

public class GisMtProductGroupsRefreshTests
{
    /// <summary>
    /// Открытые группы берутся из participants: известная группа получает русское имя, неизвестная остаётся с именем API.
    /// </summary>
    [Fact]
    public async Task Refresh_пишет_группы_с_русскими_именами()
    {
        var organization = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var repository = new FakeOrganizationRepository(organization);
        var client = new FakeTrueApiClient(["milk", "unknown-group"]);
        var sut = new GisMtProductGroupsRefreshService(
            client,
            new FakeApplicationState("1234567890", "token"),
            repository,
            new StubGisMtRequestRepository());

        var result = await sut.Refresh(organization);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, organization.GisMtProductGroups.Count);

        var milk = organization.GisMtProductGroups.Single(group => group.Name == "milk");
        Assert.Equal(8, milk.Code);
        Assert.Equal("Молочная продукция", milk.GroupName);

        var unknown = organization.GisMtProductGroups.Single(group => group.Name == "unknown-group");
        Assert.Equal("unknown-group", unknown.GroupName);
        Assert.True(repository.Saved);
    }

    /// <summary>
    /// Без токена True API группы не запрашиваются, сохранённый список не меняется.
    /// </summary>
    [Fact]
    public async Task Refresh_без_токена_возвращает_отказ()
    {
        var organization = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            GisMtProductGroups = [new() { Code = 8, Name = "milk", GroupName = "Молочная продукция" }]
        };
        var repository = new FakeOrganizationRepository(organization);
        var client = new FakeTrueApiClient(["water"]);
        var sut = new GisMtProductGroupsRefreshService(
            client,
            new FakeApplicationState("1234567890", ""),
            repository,
            new StubGisMtRequestRepository());

        var result = await sut.Refresh(organization);

        Assert.True(result.IsFailure);
        Assert.Contains("токен", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, client.ParticipantsCalls);
        Assert.Equal("milk", Assert.Single(organization.GisMtProductGroups).Name);
        Assert.False(repository.Saved);
    }

    /// <summary>
    /// Успешный participants остаётся в журнале вместе с телом ответа.
    /// </summary>
    [Fact]
    public async Task Refresh_пишет_журнал_participants()
    {
        var organization = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var requests = new StubGisMtRequestRepository();
        var sut = new GisMtProductGroupsRefreshService(
            new FakeTrueApiClient(["milk"]),
            new FakeApplicationState("1234567890", "token"),
            new FakeOrganizationRepository(organization),
            requests);

        var result = await sut.Refresh(organization);

        Assert.True(result.IsSuccess);
        var entry = Assert.Single(requests.Records);
        Assert.Equal("participants", entry.Method);
        Assert.True(entry.Completed);
        Assert.False(string.IsNullOrWhiteSpace(entry.ResponseBody));
        Assert.DoesNotContain("token", entry.RequestBody);
    }

    /// <summary>
    /// В журнал кладётся тело ответа True API, а не повторно собранный список имён групп.
    /// </summary>
    [Fact]
    public async Task Журнал_participants_хранит_сырой_ответ()
    {
        var raw = """[{"inn":"1234567890","productGroups":["milk"]}]""";
        var organization = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var requests = new StubGisMtRequestRepository();
        var sut = new GisMtProductGroupsRefreshService(
            new FakeTrueApiClient(["milk"], raw),
            new FakeApplicationState("1234567890", "token"),
            new FakeOrganizationRepository(organization),
            requests);

        var result = await sut.Refresh(organization);

        Assert.True(result.IsSuccess);
        Assert.Equal(raw, Assert.Single(requests.Records).ResponseBody);
    }

    /// <summary>
    /// Без токена в журнал уходит participants с признаком незавершения: видно, почему групп нет.
    /// </summary>
    [Fact]
    public async Task Без_токена_журнал_пишет_отказ()
    {
        var organization = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var requests = new StubGisMtRequestRepository();
        var sut = new GisMtProductGroupsRefreshService(
            new FakeTrueApiClient(["milk"]),
            new FakeApplicationState("1234567890", ""),
            new FakeOrganizationRepository(organization),
            requests);

        var result = await sut.Refresh(organization);

        Assert.True(result.IsFailure);
        var entry = Assert.Single(requests.Records);
        Assert.Equal("participants", entry.Method);
        Assert.Equal("1234567890", entry.OrganizationId);
        Assert.False(entry.Completed);
        Assert.Contains("токен", entry.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(string.Empty, entry.ResponseBody);
    }

    /// <summary>
    /// Отказ HTTP по participants тоже остаётся в журнале с текстом ошибки.
    /// </summary>
    [Fact]
    public async Task Ошибка_http_журнал_пишет_отказ()
    {
        var organization = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var requests = new StubGisMtRequestRepository();
        var sut = new GisMtProductGroupsRefreshService(
            new FakeTrueApiClient(["milk"], failure: "Честный знак недоступен"),
            new FakeApplicationState("1234567890", "token"),
            new FakeOrganizationRepository(organization),
            requests);

        var result = await sut.Refresh(organization);

        Assert.True(result.IsFailure);
        var entry = Assert.Single(requests.Records);
        Assert.False(entry.Completed);
        Assert.Contains("недоступен", entry.Error);
        Assert.Equal(string.Empty, entry.ResponseBody);
    }

    /// <summary>
    /// Пустой список групп — отказ в журнале вместе с сырым телом ответа.
    /// </summary>
    [Fact]
    public async Task Пустой_список_групп_журнал_пишет_ответ()
    {
        var raw = """[{"inn":"1234567890","productGroups":[]}]""";
        var organization = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var requests = new StubGisMtRequestRepository();
        var sut = new GisMtProductGroupsRefreshService(
            new FakeTrueApiClient([], raw),
            new FakeApplicationState("1234567890", "token"),
            new FakeOrganizationRepository(organization),
            requests);

        var result = await sut.Refresh(organization);

        Assert.True(result.IsFailure);
        var entry = Assert.Single(requests.Records);
        Assert.False(entry.Completed);
        Assert.Contains("товарной группы", entry.Error);
        Assert.Equal(raw, entry.ResponseBody);
    }

    /// <summary>
    /// Ошибка сохранения карточки не пропадает из журнала: тело ответа уже получено.
    /// </summary>
    [Fact]
    public async Task Ошибка_сохранения_карточки_журнал_пишет_ответ()
    {
        var raw = """[{"inn":"1234567890","productGroups":["milk"]}]""";
        var organization = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var requests = new StubGisMtRequestRepository();
        var repository = new FakeOrganizationRepository(organization)
        {
            UpdateResult = Result.Failure("CouchDB недоступна")
        };
        var sut = new GisMtProductGroupsRefreshService(
            new FakeTrueApiClient(["milk"], raw),
            new FakeApplicationState("1234567890", "token"),
            repository,
            requests);

        var result = await sut.Refresh(organization);

        Assert.True(result.IsFailure);
        var entry = Assert.Single(requests.Records);
        Assert.False(entry.Completed);
        Assert.Contains("CouchDB", entry.Error);
        Assert.Equal(raw, entry.ResponseBody);
    }

    /// <summary>
    /// Отказ HTTP пишется в журнал коротким текстом, тело ответа Честного знака — отдельным полем.
    /// </summary>
    [Fact]
    public async Task Ошибка_http_пишет_тело_ответа_в_журнал()
    {
        var organization = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var requests = new StubGisMtRequestRepository();
        var sut = new GisMtProductGroupsRefreshService(
            new FakeTrueApiClient(
                ["milk"],
                failure: "https://markirovka.crpt.ru/api/v3/true-api/participants?inns=1234567890 вернул 500: {\"error\":\"boom\"}"),
            new FakeApplicationState("1234567890", "token"),
            new FakeOrganizationRepository(organization),
            requests);

        var result = await sut.Refresh(organization);

        Assert.True(result.IsFailure);
        var entry = Assert.Single(requests.Records);
        Assert.False(entry.Completed);
        Assert.Equal("/api/v3/true-api/participants вернул 500", entry.Error);
        Assert.Equal("{\"error\":\"boom\"}", entry.ResponseBody);
        Assert.Equal("/api/v3/true-api/participants вернул 500", result.Error);
    }

    /// <summary>
    /// 200 с не-JSON: клиент отдаёт отказ с телом, строка журнала всё равно пишется.
    /// </summary>
    [Fact]
    public async Task Не_json_ответ_участника_пишется_в_журнал()
    {
        var organization = new OrganizationEntity { Id = "o1", Name = "Орг", Inn = "1234567890" };
        var requests = new StubGisMtRequestRepository();
        var sut = new GisMtProductGroupsRefreshService(
            new FakeTrueApiClient(
                ["milk"],
                failure: "/api/v3/true-api/participants вернул 200 без JSON: not-json"),
            new FakeApplicationState("1234567890", "token"),
            new FakeOrganizationRepository(organization),
            requests);

        var result = await sut.Refresh(organization);

        Assert.True(result.IsFailure);
        var entry = Assert.Single(requests.Records);
        Assert.False(entry.Completed);
        Assert.Equal("/api/v3/true-api/participants вернул 200 без JSON", entry.Error);
        Assert.Equal("not-json", entry.ResponseBody);
    }

    /// <summary>
    /// Группы пишутся в карточку, прочитанную заново: иначе снимок начала круга вернул бы старые флаги
    /// и время списания. Список на объекте круга обновляется отдельно — им пользуются УПД и остатки этого круга.
    /// </summary>
    [Fact]
    public async Task Refresh_пишет_группы_в_свежую_карточку()
    {
        var round = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            GisMtSettings = new OrganizationGisMtSettings { AutoWriteOff = false, WriteOffTime = "05:00" }
        };
        var screen = new OrganizationEntity
        {
            Id = "o1",
            Name = "Орг",
            Inn = "1234567890",
            GisMtSettings = new OrganizationGisMtSettings { AutoWriteOff = true, WriteOffTime = "07:30" }
        };
        var repository = new FakeOrganizationRepository(round) { Card = screen };
        var sut = new GisMtProductGroupsRefreshService(
            new FakeTrueApiClient(["milk"]),
            new FakeApplicationState("1234567890", "token"),
            repository,
            new StubGisMtRequestRepository());

        var result = await sut.Refresh(round);

        Assert.True(result.IsSuccess);
        Assert.Same(screen, repository.Stored);
        Assert.True(repository.Stored!.GisMtSettings!.AutoWriteOff);
        Assert.Equal("07:30", repository.Stored.GisMtSettings.WriteOffTime);
        Assert.Equal("milk", Assert.Single(repository.Stored.GisMtProductGroups).Name);
        Assert.Equal("milk", Assert.Single(round.GisMtProductGroups).Name);
    }

    private sealed class FakeTrueApiClient(List<string> groups, string? raw = null, string? failure = null) : IGisMtTrueApiClient
    {
        public string Raw { get; } = raw ?? string.Empty;

        public int ParticipantsCalls { get; private set; }

        public Task<Result<GisMtParticipants>> Participants(
            string token,
            string inn,
            CancellationToken cancellationToken = default)
        {
            ParticipantsCalls++;
            if (!string.IsNullOrEmpty(failure))
                return Task.FromResult(Result.Failure<GisMtParticipants>(failure));

            return Task.FromResult(Result.Success(new GisMtParticipants
            {
                Json = Raw.Length > 0 ? Raw : System.Text.Json.JsonSerializer.Serialize(groups),
                Groups = groups
            }));
        }

        public Task<Result<string>> DocumentList(
            string token,
            string productGroup,
            string receiverInn,
            DateTime dateFrom,
            DateTime dateTo,
            IReadOnlyCollection<string> documentTypes,
            string? did = null,
            string? orderedColumnValue = null,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<Result<string>> DocumentInfo(
            string token,
            string documentId,
            string productGroup,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<Result<List<string>>> CisesInfo(
            string token,
            IReadOnlyCollection<string> cises,
            string? productGroup = null,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<Result<List<string>>> AggregatedList(
            string token,
            IReadOnlyCollection<string> cises,
            string? productGroup = null,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<Result<string>> CisesSearch(
            string token,
            string productGroup,
            string status,
            int perPage = 1000,
            string? lastEmissionDate = null,
            string? sgtin = null,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<Result<string>> ProductInfo(
            string token,
            IReadOnlyCollection<string> gtins,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<Result<string>> CreateReceipt(
            string token,
            string productGroup,
            string productDocument,
            string signature,
            CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private sealed class FakeApplicationState(string inn, string token) : IApplicationState
    {
        public void DbStateUpdate(bool isOnline) { }
        public bool DbState() => true;
        public void UpdateNeedRestart(bool need) { }
        public bool NeedRestart() => false;
        public void UpdateTrueApiToken(string inn, string token, DateTime lifeUntil) { }
        public TrueApiToken TrueApiToken(string value) => value == inn ? new TrueApiToken { Token = token } : new();
        public IReadOnlyList<TrueApiToken> TrueApiTokens() => [];
        public void UpdateXApiKey(string inn, string key, DateTime lifeUntil) { }
        public TrueApiToken XApiKey(string inn) => new();
        public IReadOnlyList<TrueApiToken> XApiKeys() => [];
        public void PostponeXApiKey(string inn, DateTime nextAttempt) { }
        public DateTime? XApiKeyPostponedUntil(string inn) => null;
        public void ClearXApiKeyPostpone(string inn) { }
        public void MarkGisMtPushPending() { }
        public bool GisMtPushPending() => false;
        public void ClearGisMtPushPending() { }
    }

    private sealed class FakeOrganizationRepository(OrganizationEntity organization) : IOrganizationRepository
    {
        public bool Saved { get; private set; }

        /// <summary>Что вернёт GetById: карточка, какой она стала после сохранения с экрана.</summary>
        public OrganizationEntity Card { get; set; } = organization;

        public Result? UpdateResult { get; set; }

        /// <summary>Карточка, которую принял Update.</summary>
        public OrganizationEntity? Stored { get; private set; }

        public Task<Result> Create(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(OrganizationEntity entity)
        {
            if (UpdateResult is { IsFailure: true } failure)
                return Task.FromResult(failure);

            Saved = true;
            Stored = entity;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<OrganizationEntity>> GetById(string id) =>
            Task.FromResult(Result.Success(Card));

        public Task<Result<OrganizationEntity>> GetByInn(string inn) =>
            Task.FromResult(Result.Success(organization));

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<OrganizationEntity>> List(int pageNumber, int pageSize) =>
            throw new NotImplementedException();

        public Task<List<OrganizationEntity>> All() => Task.FromResult(new List<OrganizationEntity> { organization });
    }
}
