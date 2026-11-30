using System.Net;
using System.Text;
using CouchDb.Repositories;
using Domain.Configuration;
using Domain.Configuration.Interfaces;
using Domain.Configuration.Options;
using Microsoft.Extensions.Logging.Abstractions;

namespace CouchDb.Tests;

/// <summary>
/// Пустой успех закрывает перенос. Его можно отдать только когда базы нет или в ней нет строк.
/// </summary>
public class GisMtLegacyMarkSourceTests
{
    [Fact]
    public async Task Выключенная_база_не_успех()
    {
        var source = Create(enable: false, _ => new HttpResponseMessage(HttpStatusCode.OK));

        var result = await source.Read(CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public async Task Строки_без_data_не_успех()
    {
        var source = Create(enable: true, request =>
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            if (path.Contains("_all_docs", StringComparison.Ordinal))
            {
                return Json("""
                    {"rows":[{"id":"m1","doc":{"_id":"m1","_rev":"1-a"}}]}
                    """);
            }

            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var result = await source.Read(CancellationToken.None);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task Нет_базы_и_пустой_all_docs_остаются_пустым_успехом()
    {
        var missing = Create(enable: true, _ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var empty = Create(enable: true, request =>
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            if (path.Contains("_all_docs", StringComparison.Ordinal))
                return Json("""{"rows":[]}""");

            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var missingResult = await missing.Read(CancellationToken.None);
        var emptyResult = await empty.Read(CancellationToken.None);

        Assert.True(missingResult.IsSuccess);
        Assert.Empty(missingResult.Value);
        Assert.True(emptyResult.IsSuccess);
        Assert.Empty(emptyResult.Value);
    }

    private static GisMtLegacyMarkSource Create(
        bool enable,
        Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new Factory(new Handler(respond)), new ParametersStub(enable), NullLogger<GisMtLegacyMarkSource>.Instance);

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class ParametersStub(bool enable) : IParametersService
    {
        public Task<Parameters> Current() => Task.FromResult(new Parameters
        {
            DatabaseConnection = new DatabaseConnection
            {
                Enable = enable,
                NetAddress = "http://localhost:5984/",
                UserName = "admin",
                Password = "admin"
            }
        });

        public Task<bool> Update(Parameters parameters) => Task.FromResult(true);
    }
}
