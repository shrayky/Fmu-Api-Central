using CouchDb.Repositories;
using CouchDB.Driver;
using CouchDB.Driver.Options;
using Domain.AppState.Interfaces;
using Domain.Configuration;
using Domain.Configuration.Interfaces;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Domain.TrueApiIntegration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CouchDb.Tests;

public class GisMtDocumentRepositoryTests
{
    /// <summary>
    /// Выключенная база не притворяется отсутствующим номером: карточка не должна ответить 404.
    /// </summary>
    [Fact]
    public async Task Выключенная_база_это_ошибка_чтения()
    {
        var sut = Create(dbOnline: false);

        var result = await sut.Get("ON_1");

        Assert.True(result.IsFailure);
        Assert.Equal("БД недоступна сейчас", result.Error);
        Assert.False(GisMtDocumentCard.IsMissing(result));
    }

    /// <summary>
    /// Обрыв CouchDB при включённой базе — ошибка, не пустой документ.
    /// </summary>
    [Fact]
    public async Task Сбой_чтения_не_отсутствие_номера()
    {
        var sut = Create(dbOnline: true);

        var result = await sut.Get("ON_1");

        Assert.True(result.IsFailure);
        Assert.False(GisMtDocumentCard.IsMissing(result));
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    private static GisMtDocumentRepository Create(bool dbOnline)
    {
        var httpClient = new HttpClient { Timeout = TimeSpan.FromMilliseconds(200) };
        var client = new CouchClient(
            "http://127.0.0.1:1",
            new BasicCredentials("n", "n"),
            new CouchClientOptions { HttpClient = httpClient, ThrowOnQueryWarning = false });

        var services = new ServiceCollection();
        services.AddSingleton(new Context(client));
        services.AddSingleton<IParametersService>(new FakeParameters());
        services.AddSingleton<IApplicationState>(new FakeAppState(dbOnline));
        services.AddSingleton(NullLogger<GisMtDocumentEntity>.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

        return new GisMtDocumentRepository(services.BuildServiceProvider());
    }

    private sealed class FakeParameters : IParametersService
    {
        public Task<Parameters> Current() => Task.FromResult(new Parameters());
        public Task<bool> Update(Parameters parameters) => Task.FromResult(true);
    }

    private sealed class FakeAppState(bool dbOnline) : IApplicationState
    {
        public bool DbState() => dbOnline;
        public void DbStateUpdate(bool isOnline) { }
        public bool NeedRestart() => false;
        public void UpdateNeedRestart(bool need) { }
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
        public bool GisMtPushPending() => false;
        public void ClearGisMtPushPending() { }
    }
}
