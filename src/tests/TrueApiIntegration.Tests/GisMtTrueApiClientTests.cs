using System.Net;
using System.Text;
using System.Text.Json;
using Domain.Configuration;
using Domain.Configuration.Interfaces;
using Domain.Configuration.Options;
using Domain.GisMt;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TrueApiIntegration.Services;

namespace TrueApiIntegration.Tests;

public class GisMtTrueApiClientTests
{
    /// <summary>
    /// Ответ участника перечисляет товарные группы — клиент отдаёт только их имена.
    /// </summary>
    [Fact]
    public async Task Participants_возвращает_товарные_группы_участника()
    {
        var handler = new StubHandler(_ => Json("""[{"productGroups":["milk","water"]}]"""));
        var client = CreateSut(handler);

        var result = await client.Participants("token", "7700000000");

        Assert.True(result.IsSuccess);
        Assert.Equal(["milk", "water"], result.Value.Groups);
        Assert.Contains("\"productGroups\":[\"milk\",\"water\"]", result.Value.Json);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://markirovka.crpt.ru/api/v3/true-api/participants?inns=7700000000",
            request.Uri);
        Assert.Equal("Bearer token", request.Authorization);
    }

    /// <summary>
    /// Ошибка Честного знака возвращает отказ с телом ответа, наружу исключение не летит.
    /// </summary>
    [Fact]
    public async Task Ответ_500_возвращает_отказ_с_телом()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("boom", Encoding.UTF8, "application/json")
        });
        var client = CreateSut(handler);

        var result = await client.ProductInfo("token", ["04610000000001"]);

        Assert.True(result.IsFailure);
        Assert.Contains("500", result.Error);
        Assert.Contains("boom", result.Error);
    }

    /// <summary>
    /// cises/info принимает не больше 1000 кодов: 1001 код уходит двумя запросами.
    /// </summary>
    [Fact]
    public async Task CisesInfo_делит_коды_на_пачки_по_1000()
    {
        var handler = new StubHandler(_ => Json("[]"));
        var client = CreateSut(handler);
        var cises = Enumerable.Range(0, 1001).Select(index => $"c{index}").ToList();

        var result = await client.CisesInfo("token", cises);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Count);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Post, request.Method));
        Assert.Equal(1000, handler.Requests[0].CisesCount);
        Assert.Equal(1, handler.Requests[1].CisesCount);
    }

    /// <summary>
    /// Вложения упаковок запрашиваются пачками по 1000 массивом кодов с товарной группой.
    /// </summary>
    [Fact]
    public async Task AggregatedList_делит_коды_на_пачки_по_1000()
    {
        var handler = new StubHandler(_ => Json("{}"));
        var client = CreateSut(handler);
        var cises = Enumerable.Range(0, 1001).Select(index => $"c{index}").ToList();

        var result = await client.AggregatedList("token", cises, "milk");

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Count);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Post, request.Method));
        Assert.Equal(
            "https://markirovka.crpt.ru/api/v3/true-api/cises/aggregated/list?pg=milk",
            handler.Requests[0].Uri);
        Assert.Equal(1000, handler.Requests[0].CisesCount);
        Assert.Equal(1, handler.Requests[1].CisesCount);
    }

    /// <summary>
    /// Поиск кодов в обороте шлёт статус INTRODUCED и товарную группу.
    /// </summary>
    [Fact]
    public async Task CisesSearch_шлёт_статус_и_группу()
    {
        var handler = new StubHandler(_ => Json("""{"isLastPage":true,"result":[]}"""));
        var client = CreateSut(handler);

        var result = await client.CisesSearch("token", "milk", "INTRODUCED");

        Assert.True(result.IsSuccess);
        Assert.Contains("\"status\":\"INTRODUCED\"", handler.Requests[0].Body);
        Assert.Contains("\"productGroups\":[\"milk\"]", handler.Requests[0].Body);
    }

    /// <summary>
    /// 200 с не-JSON не бросает исключение: отказ несёт тело ответа, чтобы журнал получил его отдельным полем.
    /// </summary>
    [Fact]
    public async Task Participants_на_не_json_возвращает_отказ_с_телом()
    {
        var handler = new StubHandler(_ => Json("not-json"));
        var client = CreateSut(handler);

        var result = await client.Participants("token", "7700000000");

        Assert.True(result.IsFailure);
        Assert.Contains("200", result.Error);
        Assert.Contains("not-json", result.Error);
    }

    /// <summary>
    /// lk/documents/create отвечает идентификатором обычным текстом, без JSON-обёртки: на таком теле
    /// JsonDocument.Parse падал, и отправка заканчивалась 500, хотя документ в Честном знаке уже создан.
    /// </summary>
    [Fact]
    public async Task CreateReceipt_берёт_идентификатор_из_текста_ответа()
    {
        const string documentId = "ff8f20e5-922e-43c1-a8c6-fe63bf066467";
        var handler = new StubHandler(_ => Text(documentId));
        var client = CreateSut(handler);

        var result = await client.CreateReceipt("token", "milk", "<Файл/>", "signature");

        Assert.True(result.IsSuccess);
        Assert.Equal(documentId, result.Value);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://markirovka.crpt.ru/api/v3/true-api/lk/documents/create?pg=milk",
            request.Uri);

        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("MANUAL", body.RootElement.GetProperty("document_format").GetString());
        Assert.Equal("LK_RECEIPT", body.RootElement.GetProperty("type").GetString());
        Assert.Equal(
            Convert.ToBase64String(Encoding.UTF8.GetBytes("<Файл/>")),
            body.RootElement.GetProperty("product_document").GetString());
        Assert.Equal("signature", body.RootElement.GetProperty("signature").GetString());
    }

    /// <summary>
    /// Тот же идентификатор приходит JSON-строкой в кавычках или объектом с полем id: разбор понимает все виды.
    /// </summary>
    [Theory]
    [InlineData("\"ff8f20e5-922e-43c1-a8c6-fe63bf066467\"")]
    [InlineData("""{"id":"ff8f20e5-922e-43c1-a8c6-fe63bf066467"}""")]
    public async Task CreateReceipt_берёт_идентификатор_из_JSON(string body)
    {
        var handler = new StubHandler(_ => Json(body));
        var client = CreateSut(handler);

        var result = await client.CreateReceipt("token", "milk", "<Файл/>", "signature");

        Assert.True(result.IsSuccess);
        Assert.Equal("ff8f20e5-922e-43c1-a8c6-fe63bf066467", result.Value);
    }

    /// <summary>
    /// Тело без идентификатора — отказ, а не исключение: короткий текст уходит в акт, тело — в журнал.
    /// </summary>
    [Theory]
    [InlineData("<html><body>502 Bad Gateway</body></html>")]
    [InlineData("ok")]
    [InlineData("")]
    public async Task CreateReceipt_на_тело_без_идентификатора_возвращает_отказ_с_телом(string body)
    {
        var handler = new StubHandler(_ => Text(body));
        var client = CreateSut(handler);

        var result = await client.CreateReceipt("token", "milk", "<Файл/>", "signature");

        Assert.True(result.IsFailure);
        Assert.Equal(
            "/api/v3/true-api/lk/documents/create вернул 200 без идентификатора документа",
            GisMtHttpError.Text(result.Error));
        Assert.Equal(body, GisMtHttpError.Body(result.Error));
    }

    /// <summary>
    /// Истечение времени клиента — отказ «True API не ответил», а не остановка процесса.
    /// HttpClient на таймауте бросает OperationCanceledException, хотя токен вызова не отменён.
    /// </summary>
    [Fact]
    public async Task Таймаут_возвращает_отказ()
    {
        var handler = new StubHandler(_ => throw new TaskCanceledException("timeout"));
        var client = CreateSut(handler);

        var result = await client.ProductInfo("token", ["04610000000001"]);

        Assert.True(result.IsFailure);
        Assert.Contains("не ответил", result.Error);
    }

    /// <summary>
    /// Отмена токена вызова по-прежнему идёт исключением: это остановка процесса, а не ответ True API.
    /// </summary>
    [Fact]
    public async Task Отмена_токена_пробрасывает_исключение()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var handler = new StubHandler(_ => throw new OperationCanceledException(cts.Token));
        var client = CreateSut(handler);

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => client.ProductInfo("token", ["04610000000001"], cts.Token));
    }

    /// <summary>
    /// Клиент ГИС МТ ждёт True API три минуты: пачка cises/info на 1000 кодов не укладывается в 30 секунд.
    /// Загрузчик токенов остаётся на прежних 30 секундах.
    /// </summary>
    [Fact]
    public void Таймаут_клиента_три_минуты()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTrueApiIntegration();

        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        Assert.Equal(TimeSpan.FromMinutes(3), factory.CreateClient(GisMtTrueApiClient.HttpClientName).Timeout);
        Assert.Equal(TimeSpan.FromSeconds(30), factory.CreateClient("TrueApiIntegration").Timeout);
    }

    /// <summary>
    /// Таймаут берётся из настроек на каждый запрос: смена значения не требует перезапуска.
    /// </summary>
    [Fact]
    public async Task Таймаут_берётся_из_настроек()
    {
        var handler = new StubHandler(_ => Json("[]"));
        var factory = new StubFactory(handler);
        var client = new GisMtTrueApiClient(
            factory,
            new StubParameters(240),
            NullLogger<GisMtTrueApiClient>.Instance);

        await client.ProductInfo("token", ["04610000000001"]);

        Assert.Equal(TimeSpan.FromSeconds(240), factory.Created!.Timeout);
    }

    private static GisMtTrueApiClient CreateSut(StubHandler handler) =>
        new(new StubFactory(handler), new StubParameters(180), NullLogger<GisMtTrueApiClient>.Instance);

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Text(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "text/plain")
    };

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient? Created { get; private set; }

        public HttpClient CreateClient(string name) => Created = new(handler, disposeHandler: false);
    }

    private sealed class StubParameters(int trueApiSeconds) : IParametersService
    {
        public Parameters Value { get; } = new()
        {
            ServerSettings = new ServerSettings { GisMtTrueApiTimeoutSeconds = trueApiSeconds }
        };

        public Task<Parameters> Current() => Task.FromResult(Value);

        public Task<bool> Update(Parameters parameters) => Task.FromResult(true);
    }

    private sealed class RecordedRequest
    {
        public HttpMethod Method { get; init; } = HttpMethod.Get;

        public string Uri { get; init; } = string.Empty;

        public string Authorization { get; init; } = string.Empty;

        public string Body { get; init; } = string.Empty;

        public int CisesCount { get; init; }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content == null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);

            Requests.Add(new RecordedRequest
            {
                Method = request.Method,
                Uri = request.RequestUri?.ToString() ?? string.Empty,
                Authorization = request.Headers.Authorization?.ToString() ?? string.Empty,
                Body = body,
                CisesCount = CountCises(body)
            });

            return responder(request);
        }

        private static int CountCises(string body)
        {
            if (string.IsNullOrWhiteSpace(body) || body.TrimStart().StartsWith('{'))
                return 0;

            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<List<string>>(body)?.Count ?? 0;
            }
            catch (System.Text.Json.JsonException)
            {
                return 0;
            }
        }
    }
}
