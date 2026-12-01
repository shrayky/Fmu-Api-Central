using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TrueApiIntegration.Services;

namespace TrueApiIntegration.Tests;

public class CrptManufactureClientTests
{
    /// <summary>
    /// Первая страница списка — тот адрес, что открывает сайт, без номера страницы.
    /// </summary>
    [Fact]
    public async Task Search_первой_страницы_без_номера()
    {
        var handler = new StubHandler(_ => Json("""{"result":[],"last":true}"""));
        var client = new CrptManufactureClient(new StubFactory(handler), NullLogger<CrptManufactureClient>.Instance);

        var result = await client.Search("token", 8, 0);

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://markirovka.crpt.ru/bff-elk/v1/manufacture/search?productGroupId=8&statusExt=true",
            request.Uri);
        Assert.Equal("Bearer token", request.Authorization);
        Assert.Equal("", request.Body);
    }

    /// <summary>
    /// Следующая страница дописывает page. Иначе повторный запрос снова вернёт первую.
    /// </summary>
    [Fact]
    public async Task Search_следующей_страницы_передаёт_номер()
    {
        var handler = new StubHandler(_ => Json("""{"result":[],"last":true}"""));
        var client = new CrptManufactureClient(new StubFactory(handler), NullLogger<CrptManufactureClient>.Instance);

        var result = await client.Search("token", 8, 1);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            "https://markirovka.crpt.ru/bff-elk/v1/manufacture/search?productGroupId=8&statusExt=true&page=1",
            handler.Requests[0].Uri);
    }

    [Fact]
    public async Task Address_запрашивает_фиас()
    {
        var handler = new StubHandler(_ => Json("{}"));
        var client = new CrptManufactureClient(new StubFactory(handler), NullLogger<CrptManufactureClient>.Instance);
        const string fiasId = "0f6020a3-df0b-44b4-a346-28b9620aa461";

        var result = await client.Address("token", fiasId);

        Assert.True(result.IsSuccess);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            $"https://markirovka.crpt.ru/bff-elk/v1/address-data/address/fias?fiasId={fiasId}",
            request.Uri);
    }

    /// <summary>
    /// Добавление шлёт ровно productGroupId и fiasId. Тело ответа, даже не JSON, возвращается как есть.
    /// </summary>
    [Fact]
    public async Task Add_шлёт_группу_и_фиас()
    {
        var handler = new StubHandler(_ => Text("ok"));
        var client = new CrptManufactureClient(new StubFactory(handler), NullLogger<CrptManufactureClient>.Instance);

        var result = await client.Add("token", 8, "0f6020a3-df0b-44b4-a346-28b9620aa461");

        Assert.True(result.IsSuccess);
        Assert.Equal("ok", result.Value);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://markirovka.crpt.ru/bff-elk/v1/manufacture/add", request.Uri);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(8, body.RootElement.GetProperty("productGroupId").GetInt32());
        Assert.Equal("0f6020a3-df0b-44b4-a346-28b9620aa461", body.RootElement.GetProperty("fiasId").GetString());
        Assert.Equal(2, body.RootElement.EnumerateObject().Count());
    }

    /// <summary>
    /// Ошибка сайта — отказ с кодом и телом, без исключения: журнал отделит тело от короткого текста.
    /// </summary>
    [Fact]
    public async Task Ответ_500_возвращает_отказ_с_телом()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("{\"error\":\"boom\"}", Encoding.UTF8, "application/json")
        });
        var client = new CrptManufactureClient(new StubFactory(handler), NullLogger<CrptManufactureClient>.Instance);

        var result = await client.Search("token", 8, 0);

        Assert.True(result.IsFailure);
        Assert.Contains("вернул 500", result.Error);
        Assert.Contains("boom", result.Error);
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Text(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "text/plain")
    };

    private sealed class RecordedRequest
    {
        public HttpMethod Method { get; init; } = HttpMethod.Get;

        public string Uri { get; init; } = string.Empty;

        public string Authorization { get; init; } = string.Empty;

        public string Body { get; init; } = string.Empty;
    }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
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
                Body = body
            });

            return responder(request);
        }
    }
}
