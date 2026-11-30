using System.Globalization;
using Application.GisMt.Services;
using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Configuration.Interfaces;
using Domain.Entitys.Organization;
using Domain.Entitys.Organization.Interfaces;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Domain.GisMt.Models;
using Domain.TrueApiIntegration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TrueApiIntegration.Workers;

/// <summary>
/// Фоновые проходы ГИС МТ по каждой организации с включённым True API:
/// товарные группы, УПД, остатки, списание просроченных марок и статусы актов.
/// Живёт дольше запроса, поэтому scoped-сервисы берёт из своего scope на круг.
/// </summary>
public class GisMtDirectWorker(
    IServiceScopeFactory scopeFactory,
    GisMtJobStatus jobs,
    ILogger<GisMtDirectWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Первый круг стартует позже загрузчика токенов True API: без токена любой проход вернул бы отказ.
    /// </summary>
    private static readonly TimeSpan StartupDelay = StartupPause();

    private static TimeSpan StartupPause()
    {
#if DEBUG
        return TimeSpan.FromSeconds(90);
#else
        return TimeSpan.FromMinutes(TrueApiTokenDefaults.StartDelayMinutes + 2);
#endif
    }

    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly GisMtJobStatus _jobs = jobs;
    private readonly ILogger<GisMtDirectWorker> _logger = logger;

    private readonly Dictionary<string, DateTime> _lastGroups = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _lastDocuments = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateOnly> _lastStock = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateOnly> _lastWriteOff = new(StringComparer.Ordinal);

    /// <summary>
    /// Списание стартует только после отметки переноса. Иначе старая пометка Sold потеряна, а акт уже уйдёт.
    /// </summary>
    private bool _writeOffReady;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
            _writeOffReady = await ImportMarks(stoppingToken);
            if (_writeOffReady)
                await RecoverWriteOff(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Первый круг ГИС МТ не начат");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Round(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Круг ГИС МТ завершился ошибкой");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Один круг: все организации, затем очистка журнала запросов по сроку хранения.
    /// </summary>
    private async Task Round(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;

        var parameters = provider.GetRequiredService<IParametersService>();
        var organizations = provider.GetRequiredService<IOrganizationRepository>();
        var requests = provider.GetRequiredService<IGisMtRequestRepository>();
        var applicationState = provider.GetRequiredService<IApplicationState>();
        var statuses = provider.GetRequiredService<GisMtLastStatusWriter>();

        var services = new GisMtPasses(
            provider.GetRequiredService<GisMtProductGroupsRefreshService>(),
            provider.GetRequiredService<GisMtDocumentsSyncService>(),
            provider.GetRequiredService<GisMtStockLoadService>(),
            provider.GetRequiredService<GisMtWriteOffService>());

        var configuration = await parameters.Current();
        var groupsInterval = configuration.ServerSettings.GroupsInterval();
        var utcNow = DateTime.UtcNow;
        var localNow = DateTime.Now;

        List<OrganizationEntity> all;

        try
        {
            all = await organizations.All();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ГИС МТ: не удалось прочитать организации");
            return;
        }

        foreach (var organization in all)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            if (organization.TrueApiIntegrationSettings?.Enable != true)
                continue;

            await ProcessOrganization(
                organization, services, statuses, applicationState, groupsInterval, utcNow, localNow, cancellationToken);
        }

        var cleanup = await requests.DeleteExpired(
            utcNow,
            configuration.ServerSettings.RequestRetention(),
            configuration.ServerSettings.FailedRequestRetention());
        if (cleanup.IsFailure)
            _logger.LogWarning("Журнал ГИС МТ: {Error}", cleanup.Error);
    }

    private async Task ProcessOrganization(
        OrganizationEntity organization,
        GisMtPasses passes,
        GisMtLastStatusWriter statuses,
        IApplicationState applicationState,
        int groupsInterval,
        DateTime utcNow,
        DateTime localNow,
        CancellationToken cancellationToken)
    {
        var settings = organization.GisMtSettings ?? new OrganizationGisMtSettings();
        settings.Normalize();
        var inn = organization.Inn;

        if (string.IsNullOrWhiteSpace(applicationState.TrueApiToken(inn).Token))
        {
            foreach (var kind in GisMtJobKinds.All)
                _jobs.NoToken(inn, kind, Moment(utcNow), Moment(utcNow.AddMinutes(1)));

            return;
        }

        if (GisMtSchedule.IntervalDue(Last(_lastGroups, inn), groupsInterval, utcNow))
            await Step(
                organization,
                statuses,
                GisMtJobKinds.ProductGroups,
                async _ =>
                {
                    var result = await passes.ProductGroups.Refresh(organization, cancellationToken);
                    return result.IsSuccess
                        ? Result.Success(new GisMtSyncReport())
                        : Result.Failure<GisMtSyncReport>(result.Error);
                },
                utcNow,
                () => _lastGroups[inn] = utcNow,
                Moment(GisMtSchedule.NextInterval(utcNow, groupsInterval)));

        if (settings.LoadDocuments
            && GisMtSchedule.IntervalDue(Last(_lastDocuments, inn), settings.DocumentsPollIntervalMinutes, utcNow))
            await Step(
                organization,
                statuses,
                GisMtJobKinds.Documents,
                async progress => await passes.Documents.Sync(organization, utcNow, progress, cancellationToken),
                utcNow,
                () => _lastDocuments[inn] = utcNow,
                Moment(GisMtSchedule.NextInterval(utcNow, settings.DocumentsPollIntervalMinutes)));

        var stockTime = Clock(settings.StockLoadTime, new TimeOnly(1, 0));
        if (GisMtSchedule.Due(stockTime, LastDate(_lastStock, inn), localNow))
            await Step(
                organization,
                statuses,
                GisMtJobKinds.Stock,
                async progress => await passes.Stock.Load(organization, progress, cancellationToken),
                utcNow,
                () => _lastStock[inn] = DateOnly.FromDateTime(localNow),
                Moment(GisMtSchedule.NextDaily(stockTime, localNow)));

        var writeOffTime = Clock(settings.WriteOffTime, new TimeOnly(5, 0));
        if (_writeOffReady && GisMtSchedule.Due(writeOffTime, LastDate(_lastWriteOff, inn), localNow))
            await Step(
                organization,
                statuses,
                GisMtJobKinds.WriteOff,
                async progress => await passes.WriteOff.Run(organization, utcNow, progress, cancellationToken),
                utcNow,
                () => _lastWriteOff[inn] = DateOnly.FromDateTime(localNow),
                Moment(GisMtSchedule.NextDaily(writeOffTime, localNow)));

        // Статусы опрашиваются каждый круг: обработка акта в Честном знаке занимает минуты,
        // а не сутки. Пауза между проверками одного акта — в GisMtReceiptRules.
        await CheckReceiptStatuses(organization, passes.WriteOff, utcNow, cancellationToken);
    }

    /// <summary>
    /// Опрос статусов актов не пишет GisMtLastStatus: минутный проход затирал бы статус суточных циклов.
    /// Ошибка видна в строке «Статусы актов» вкладки «Фоновые задачи».
    /// </summary>
    private async Task CheckReceiptStatuses(
        OrganizationEntity organization,
        GisMtWriteOffService writeOff,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        string error;
        var note = string.Empty;
        var nextAt = Moment(utcNow.AddMinutes(1));

        _jobs.Begin(organization.Inn, GisMtJobKinds.ReceiptStatuses, DateTimeOffset.Now, nextAt);

        try
        {
            var result = await writeOff.CheckStatuses(organization, utcNow, cancellationToken);
            error = Describe(result);

            if (result.IsSuccess)
                note = GisMtJobStatusText.Summary(GisMtJobKinds.ReceiptStatuses, result.Value);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ГИС МТ: статусы актов для {Inn}", organization.Inn);
            error = ex.Message;
        }

        _jobs.Finish(
            organization.Inn,
            GisMtJobKinds.ReceiptStatuses,
            DateTimeOffset.Now,
            note,
            error,
            nextAt);
    }

    /// <summary>
    /// Дописывает акты, отправка которых прервалась остановкой процесса. Идёт до первого круга:
    /// иначе пометка «списана» ждала бы следующего времени списания.
    /// </summary>
    private async Task RecoverWriteOff(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var organizations = scope.ServiceProvider.GetRequiredService<IOrganizationRepository>();
            var writeOff = scope.ServiceProvider.GetRequiredService<GisMtWriteOffService>();

            foreach (var organization in await organizations.All())
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                if (organization.TrueApiIntegrationSettings?.Enable != true)
                    continue;

                var recovered = await writeOff.Recover(organization, cancellationToken);
                if (recovered.IsFailure)
                    _logger.LogError("ГИС МТ: прерванная отправка для {Inn} не дописана: {Error}", organization.Inn, recovered.Error);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ГИС МТ: прерванная отправка не дописана");
        }
    }

    private async Task<bool> ImportMarks(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var transfer = scope.ServiceProvider.GetService<IGisMtMarksTransfer>();
        if (transfer is null)
        {
            _logger.LogError("Перенос марок ГИС МТ не зарегистрирован");
            return false;
        }

        try
        {
            var result = await transfer.Transfer(cancellationToken);
            if (result.IsSuccess)
                return true;

            _logger.LogError("Перенос марок ГИС МТ не выполнен: {Error}", result.Error);
            return false;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Перенос марок ГИС МТ не выполнен");
            return false;
        }
    }

    private async Task Step<T>(
        OrganizationEntity organization,
        GisMtLastStatusWriter statuses,
        string kind,
        Func<Action<string>, Task<Result<T>>> action,
        DateTime utcNow,
        Action markRun,
        DateTimeOffset? nextAt)
    {
        string error;
        var note = string.Empty;

        // Строка живёт в памяти и обновляется по ходу прохода: по ней видно, что проход идёт,
        // а не только чем закончился прошлый.
        _jobs.Begin(organization.Inn, kind, DateTimeOffset.Now, nextAt);

        try
        {
            var result = await action(text => _jobs.Progress(organization.Inn, kind, DateTimeOffset.Now, text));
            error = Describe(result);

            if (result.IsSuccess && result.Value is GisMtSyncReport report)
                note = GisMtJobStatusText.Summary(kind, report);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ГИС МТ {Kind} для {Inn}", kind, organization.Inn);
            error = ex.Message;
        }

        if (GisMtSchedule.Stamp(error))
            markRun();

        _jobs.Finish(organization.Inn, kind, DateTimeOffset.Now, note, error, nextAt);

        var status = new GisMtLastStatus
        {
            Code = string.IsNullOrEmpty(error) ? 200 : 0,
            Description = error,
            At = utcNow
        };

        try
        {
            // Карточка читается заново: круг идёт минутами, а с экрана её успевают сохранить.
            var saved = await statuses.Write(organization.Id, status);
            if (saved.IsFailure)
                _logger.LogWarning("ГИС МТ {Kind} для {Inn}: {Error}", kind, organization.Inn, saved.Error);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ГИС МТ {Kind} для {Inn}: ошибка сохранения статуса", kind, organization.Inn);
        }
    }

    private static string Describe<T>(Result<T> result)
    {
        if (result.IsFailure)
            return result.Error;

        return result.Value is GisMtSyncReport report ? report.Error : string.Empty;
    }

    private static DateTime? Last(Dictionary<string, DateTime> marks, string inn) =>
        marks.TryGetValue(inn, out var value) ? value : null;

    /// <summary>
    /// Локальное время следующего запуска приводится к сдвигу процесса, UTC — к нулю.
    /// </summary>
    private static DateTimeOffset Moment(DateTime value) => new(value);

    private static DateOnly? LastDate(Dictionary<string, DateOnly> marks, string inn) =>
        marks.TryGetValue(inn, out var value) ? value : null;

    private static TimeOnly Clock(string? value, TimeOnly fallback) =>
        TimeOnly.TryParseExact(
            (value ?? string.Empty).Trim(),
            "HH:mm",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var time)
            ? time
            : fallback;

    /// <summary>
    /// Проходы одного круга: берутся из scope воркера, живут до конца круга.
    /// </summary>
    private sealed record GisMtPasses(
        GisMtProductGroupsRefreshService ProductGroups,
        GisMtDocumentsSyncService Documents,
        GisMtStockLoadService Stock,
        GisMtWriteOffService WriteOff);
}
