using CSharpFunctionalExtensions;
using Domain.Entitys.AlertTemplates.Dto;
using Domain.Entitys.AlertTemplates.Interfaces;
using Messages.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

/// <summary>
/// Воркер шаблонов оповещений переживает сбой круга: обрыв связи с БД не должен останавливать хост
/// (BackgroundServiceExceptionBehavior по умолчанию — StopHost).
/// </summary>
public class AlertTemplateSendWorkerTests
{
    [Fact]
    public async Task Сбой_круга_не_останавливает_воркер()
    {
        var runService = new FailingRunService();
        var worker = new AlertTemplateSendWorker(
            NullLogger<AlertTemplateSendWorker>.Instance,
            new SingleServiceScopeFactory(runService),
            TimeSpan.Zero,
            TimeSpan.FromMilliseconds(10));

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(TimeSpan.FromMilliseconds(150));
        await worker.StopAsync(CancellationToken.None);

        Assert.True(runService.Calls >= 2, $"воркер сделал кругов: {runService.Calls}");
    }

    private sealed class FailingRunService : IAlertTemplateRunService
    {
        public int Calls { get; private set; }

        public Task<Result> RunDueTemplates(DateTime now)
        {
            Calls++;
            return Task.FromException<Result>(new InvalidOperationException("БД недоступна сейчас"));
        }

        public Task<Result<AlertDatasetResult>> Preview(string script) => throw new NotImplementedException();
    }

    private sealed class SingleServiceScopeFactory(IAlertTemplateRunService runService) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new Scope(runService);

        private sealed class Scope(IAlertTemplateRunService runService) : IServiceScope
        {
            public IServiceProvider ServiceProvider { get; } = new RunServiceProvider(runService);

            public void Dispose()
            {
            }
        }

        private sealed class RunServiceProvider(IAlertTemplateRunService runService) : IServiceProvider
        {
            public object? GetService(Type serviceType) =>
                serviceType == typeof(IAlertTemplateRunService) ? runService : null;
        }
    }
}
