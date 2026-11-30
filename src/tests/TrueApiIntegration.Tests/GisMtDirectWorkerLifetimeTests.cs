using Application.GisMt.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TrueApiIntegration.Workers;

namespace TrueApiIntegration.Tests;

public class GisMtDirectWorkerLifetimeTests
{
    /// <summary>
    /// Воркер — singleton hosted service. Scoped-сервисы он обязан брать из scope, иначе хост падает
    /// при валидации: Cannot consume scoped service from singleton.
    /// </summary>
    [Fact]
    public void Воркер_собирается_под_валидацией_scope()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<GisMtJobStatus>();
        services.AddHostedService<GisMtDirectWorker>();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        var workers = provider.GetServices<IHostedService>().ToList();
        Assert.Single(workers);
        Assert.IsType<GisMtDirectWorker>(workers[0]);
    }
}
