using Domain.Entitys.AlertTemplates.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Messages.Workers;

/// <summary>
/// Раз в минуту запускает шаблоны оповещений. Сбой круга (например, обрыв связи с БД) пишется в лог,
/// но не останавливает хост: следующий круг повторит работу, а API продолжит отвечать.
/// </summary>
public class AlertTemplateSendWorker : BackgroundService
{
    private readonly ILogger<AlertTemplateSendWorker> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeSpan _startDelay;
    private readonly TimeSpan? _period;

    public AlertTemplateSendWorker(
        ILogger<AlertTemplateSendWorker> logger,
        IServiceScopeFactory scopeFactory,
        TimeSpan? startDelay = null,
        TimeSpan? period = null)
    {
        _logger = logger;
        _scopeFactory = scopeFactory;
        _startDelay = startDelay ?? StartDelay();
        _period = period;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(_startDelay, stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var now = DateTime.Now;

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var runService = scope.ServiceProvider.GetRequiredService<IAlertTemplateRunService>();
                var runResult = await runService.RunDueTemplates(now);

                if (runResult.IsFailure)
                    _logger.LogError("Ошибка запуска шаблонов оповещений: {Error}", runResult.Error);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Ошибка воркера шаблонов оповещений");
            }

            await Task.Delay(_period ?? UntilNextMinute(now), stoppingToken);
        }
    }

    private static TimeSpan StartDelay()
    {
#if DEBUG
        return TimeSpan.FromSeconds(25);
#else
        return TimeSpan.FromMinutes(1);
#endif
    }

    private static TimeSpan UntilNextMinute(DateTime now)
    {
        var nextMinute = now.Date.AddHours(now.Hour).AddMinutes(now.Minute + 1);
        var delay = nextMinute - DateTime.Now;

        return delay < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : delay;
    }
}
