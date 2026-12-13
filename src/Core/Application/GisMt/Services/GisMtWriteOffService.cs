using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Attributes;
using Domain.Configuration.Interfaces;
using Domain.Entitys.Organization;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Application.GisMt.Services;

/// <summary>
/// Автосписание просроченных марок: черновик акта, а при включённом флаге — подпись и отправка в ГИС МТ.
/// Пометка «списана» ставится только после успешного ответа Честного знака.
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtWriteOffService(
    IGisMtTrueApiClient client,
    IGisMtMarkRepository marks,
    IGisMtReceiptRepository receipts,
    IGisMtReceiptSigner signer,
    IGisMtRequestRepository requests,
    IApplicationState applicationState,
    IParametersService parameters,
    ILogger<GisMtWriteOffService> logger)
{
    /// <summary>
    /// Текст прерванной отправки: остановка процесса оставляет акт `error` или, если идентификатор уже получен,
    /// дописывает его на следующем старте.
    /// </summary>
    private const string InterruptedError = "Отправка прервана остановкой процесса";

    /// <summary>
    /// Текст акта, у которого после сверки с оборотом не осталось ни одного кода.
    /// </summary>
    private const string AllMarksGone = "Все марки акта выбыли из оборота: списывать нечего";

    private const string DraftEmpty = "В группе не осталось просроченных марок";

    private readonly IGisMtTrueApiClient _client = client;
    private readonly IGisMtMarkRepository _marks = marks;
    private readonly IGisMtReceiptRepository _receipts = receipts;
    private readonly IGisMtReceiptSigner _signer = signer;
    private readonly IGisMtRequestRepository _requests = requests;
    private readonly IApplicationState _applicationState = applicationState;
    private readonly IParametersService _parameters = parameters;
    private readonly ILogger<GisMtWriteOffService> _logger = logger;

    /// <summary>
    /// Проход списания просроченных марок организации. Шаги прохода уходят в progress:
    /// по ним вкладка «Фоновые задачи» показывает, сколько уже сделано, пока проход идёт.
    /// </summary>
    public async Task<Result<GisMtSyncReport>> Run(
        OrganizationEntity organization,
        DateTime utcNow,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var settings = organization.GisMtSettings ?? new OrganizationGisMtSettings();
        settings.Normalize();

        if (!settings.AutoWriteOff)
            return Result.Success(new GisMtSyncReport { Note = "автосписание выключено" });

        if (string.IsNullOrWhiteSpace(_applicationState.TrueApiToken(organization.Inn).Token))
            return Result.Failure<GisMtSyncReport>("Нет Bearer-токена True API");

        var started = DateTimeOffset.UtcNow;
        _logger.LogInformation("ГИС МТ: списание просроченных {Inn} начато", organization.Inn);

        GisMtSyncReport? report = null;
        var failure = string.Empty;

        try
        {
            var result = await Execute(organization, settings, utcNow, progress, cancellationToken);
            if (result.IsFailure)
                failure = result.Error;
            else
                report = result.Value;

            return result;
        }
        finally
        {
            // Окончание пишется и при отмене: по логу видно, что проход прервался, а не завис.
            LogFinished(organization.Inn, report, failure, DateTimeOffset.UtcNow - started);
        }
    }

    private async Task<Result<GisMtSyncReport>> Execute(
        OrganizationEntity organization,
        OrganizationGisMtSettings settings,
        DateTime utcNow,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        var report = new GisMtSyncReport();

        var lineLimit = (await _parameters.Current()).ServerSettings.ReceiptLines();
        var expired = await ReadExpired(organization.Inn, utcNow, lineLimit);
        if (expired.IsFailure)
            return Result.Failure<GisMtSyncReport>(expired.Error);

        progress?.Invoke($"просроченных марок {expired.Value.Count}");

        var errors = new List<string>();

        if (expired.Value.Count > 0)
        {
            report.MarksExpired = expired.Value.Count;

            var selected = await SelectSendable(organization, expired.Value, cancellationToken);
            if (selected.IsFailure)
            {
                report.Error = selected.Error;
                return Result.Success(report);
            }

            _logger.LogInformation(
                "ГИС МТ: просроченных марок {Total}, после сверки с оборотом осталось {Left}, выбыло {Gone}",
                expired.Value.Count,
                selected.Value.Kept.Count,
                selected.Value.Gone.Count);

            report.MarksGone = selected.Value.Gone.Count;
            report.MarksPackages = selected.Value.PackagesRemoved;

            var sending = await _receipts.Sending(organization.Inn);
            if (sending.IsFailure)
            {
                report.Error = sending.Error;
                return Result.Success(report);
            }

            var sendingCises = sending.Value
                .SelectMany(receipt => receipt.Lines)
                .Select(line => line.Cis)
                .Where(cis => !string.IsNullOrEmpty(cis))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            report.MarksSending = selected.Value.Kept.Count(mark => sendingCises.Contains(mark.Cis));

            var formed = GisMtReceiptRules.Take(selected.Value.Kept, sendingCises, utcNow, lineLimit);
            var placed = await ReplaceDrafts(organization.Inn, formed, utcNow, cancellationToken);
            if (placed.IsFailure)
            {
                report.Error = placed.Error;
                return Result.Success(report);
            }

            errors.AddRange(placed.Value.Errors);
            report.ReceiptsCreated = placed.Value.Drafts.Count;
            report.MarksAdded = placed.Value.Drafts.Sum(receipt => receipt.Lines.Count);

            _logger.LogInformation(
                "ГИС МТ: актов списания создано {Count}, марок в них {Marks}",
                report.ReceiptsCreated,
                report.MarksAdded);

            progress?.Invoke($"актов {report.ReceiptsCreated}, марок в черновиках {report.MarksAdded}");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var drafts = await _receipts.Drafts(organization.Inn);
        if (drafts.IsFailure)
        {
            errors.Add(drafts.Error);
            report.Error = string.Join("; ", errors);
            return Result.Success(report);
        }

        // Черновик живёт до отправки: перед отправкой (и раз в сутки без неё) строки сверяются
        // с остатками, а дата обработки обновляется, чтобы по списку было видно работу фона.
        var sendable = new List<GisMtReceiptEntity>();

        foreach (var draft in drafts.Value)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            // Пока шёл проход, акт могли отправить из карточки: чужой статус и номер документа
            // не затираем — иначе отправленный акт станет пустым черновиком.
            var current = await _receipts.Get(draft.Id);
            if (current.IsFailure)
            {
                errors.Add($"акт {draft.Id}: {current.Error}");
                continue;
            }

            if (current.Value is null || current.Value.Status != GisMtReceiptStatus.Draft)
                continue;

            var actual = current.Value;

            var cleaned = await RefreshLines(organization, actual, cancellationToken);
            if (cleaned.IsFailure)
            {
                errors.Add($"акт {actual.Id}: {cleaned.Error}");
                continue;
            }

            if (actual.Lines.Count == 0 || cleaned.Value.AllGone)
                GisMtReceiptRules.Fail(actual, AllMarksGone);
            else
                actual.UpdatedAt = utcNow;

            if (!await _receipts.Save(actual))
            {
                errors.Add($"акт {actual.Id}: ошибка сохранения в CouchDB");
                continue;
            }

            if (actual.Status == GisMtReceiptStatus.Draft)
                sendable.Add(actual);
        }

        _logger.LogInformation("ГИС МТ: черновиков сверено с остатками {Count}", sendable.Count);

        if (!settings.SendWriteOff)
        {
            report.Error = string.Join("; ", errors);
            return Result.Success(report);
        }

        var sentCount = 0;

        foreach (var receipt in sendable)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            var sent = await Send(organization, receipt, utcNow, cancellationToken);
            if (sent.IsFailure)
            {
                errors.Add($"акт {receipt.Id}: {sent.Error}");
                _logger.LogWarning(
                    "ГИС МТ: акт {ReceiptId} организации {Inn} не отправлен: {Error}",
                    receipt.Id,
                    organization.Inn,
                    sent.Error);
                continue;
            }

            sentCount++;
            report.MarksSaved += sent.Value;

            progress?.Invoke($"отправлено актов {sentCount} из {sendable.Count}");
        }

        report.ReceiptsSent = sentCount;

        _logger.LogInformation(
            "ГИС МТ: отправлено актов {Sent}, с ошибкой {Failed}", sentCount, sendable.Count - sentCount);

        cancellationToken.ThrowIfCancellationRequested();
        report.Error = string.Join("; ", errors);
        return Result.Success(report);
    }

    /// <summary>
    /// Итог прохода в логе словами, как его видит человек: что нашлось и что с этим сделали.
    /// </summary>
    private void LogFinished(string inn, GisMtSyncReport? report, string failure, TimeSpan elapsed)
    {
        var seconds = elapsed.TotalSeconds;

        if (report is null)
        {
            if (string.IsNullOrEmpty(failure))
                _logger.LogInformation("ГИС МТ: списание {Inn} прервано через {Seconds:0.0} с", inn, seconds);
            else
                _logger.LogWarning(
                    "ГИС МТ: списание {Inn} не выполнено за {Seconds:0.0} с: {Error}", inn, seconds, failure);

            return;
        }

        var summary = GisMtJobStatusText.Summary(GisMtJobKinds.WriteOff, report);

        if (string.IsNullOrEmpty(report.Error))
        {
            _logger.LogInformation(
                "ГИС МТ: списание {Inn} завершено за {Seconds:0.0} с: {Summary}",
                inn,
                seconds,
                summary);
            return;
        }

        _logger.LogWarning(
            "ГИС МТ: списание {Inn} завершено за {Seconds:0.0} с: {Summary}; ошибки: {Error}",
            inn,
            seconds,
            summary,
            report.Error);
    }

    /// <summary>
    /// Опрос статусов отправленных актов по номеру документа ГИС МТ. Отказ в обработке возвращает
    /// марки в остаток, ошибка возврата повторяется следующим проходом.
    /// </summary>
    public async Task<Result<GisMtSyncReport>> CheckStatuses(
        OrganizationEntity organization,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var token = _applicationState.TrueApiToken(organization.Inn).Token;
        if (string.IsNullOrWhiteSpace(token))
            return Result.Failure<GisMtSyncReport>("Нет Bearer-токена True API");

        var createdAfter = utcNow.AddDays(-GisMtReceiptRules.StatusCheckMaxAgeDays);
        var report = new GisMtSyncReport();
        var errors = new List<string>();
        string? bookmark = null;

        // Финальные акты лежат в списке выше ждущих: страница берётся целиком, а слот опроса
        // занимают только акты с неокончательным статусом. Иначе старые акты не доходят до опроса.
        for (var pageIndex = 0; pageIndex < GisMtReceiptRules.StatusCheckMaxPages; pageIndex++)
        {
            var pending = await _receipts.PendingStatuses(
                organization.Inn,
                createdAfter,
                bookmark,
                GisMtReceiptRules.StatusCheckLimit);

            if (pending.IsFailure)
                return Result.Failure<GisMtSyncReport>(pending.Error);

            var page = pending.Value;
            if (page.Rows.Count == 0)
                break;

            foreach (var receipt in page.Rows)
            {
                if (cancellationToken.IsCancellationRequested
                    || report.StatusesAwaiting >= GisMtReceiptRules.StatusCheckLimit)
                    break;

                // Финальный отказ ещё держит коды списанными, пока пометка не снята: такой акт
                // не пропускается, иначе возврат марок не повторится и коды останутся занятыми.
                var awaitsRelease = GisMtCrptStatus.IsFailed(receipt.GisMtStatus)
                    && !receipt.GisMtMarksReleased;

                if (GisMtCrptStatus.IsFinal(receipt.GisMtStatus) && !awaitsRelease)
                {
                    report.StatusesSkippedFinal++;
                    continue;
                }

                if (!GisMtReceiptRules.AwaitsGisMtStatus(receipt) && !awaitsRelease)
                    continue;

                report.StatusesAwaiting++;

                var checkedNow = await CheckStatus(organization, receipt, utcNow, force: false, cancellationToken);
                if (checkedNow.IsFailure)
                {
                    errors.Add($"акт {receipt.Id}: {checkedNow.Error}");
                    continue;
                }

                if (checkedNow.Value)
                    report.StatusesChecked++;
            }

            if (cancellationToken.IsCancellationRequested
                || report.StatusesAwaiting >= GisMtReceiptRules.StatusCheckLimit)
                break;

            var next = page.Bookmark;
            if (page.Rows.Count < GisMtReceiptRules.StatusCheckLimit
                || string.IsNullOrEmpty(next)
                || next == bookmark)
                break;

            bookmark = next;
        }

        cancellationToken.ThrowIfCancellationRequested();
        report.Error = string.Join("; ", errors);
        return Result.Success(report);
    }

    /// <summary>
    /// Проверяет статус одного акта. Пока статус не окончательный, запрос повторяется после паузы;
    /// кнопка в карточке проверяет сразу. После отказа ГИС МТ марки возвращаются в остаток.
    /// </summary>
    public async Task<Result<bool>> CheckStatus(
        OrganizationEntity organization,
        GisMtReceiptEntity receipt,
        DateTime utcNow,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        if (GisMtReceiptRules.NeedsMarksRelease(receipt, utcNow, force))
            return ReleaseResult(await ReleaseMarks(organization, receipt, cancellationToken));

        if (!GisMtReceiptRules.NeedsStatusCheck(receipt, utcNow, force))
            return Result.Success(false);

        var token = _applicationState.TrueApiToken(organization.Inn).Token;
        if (string.IsNullOrWhiteSpace(token))
            return Result.Failure<bool>("Нет Bearer-токена True API");

        var info = await Tracked(
            organization,
            "doc/info",
            $"id={receipt.GisMtDocumentId}; pg={receipt.ProductGroup}",
            () => _client.DocumentInfo(
                token,
                receipt.GisMtDocumentId,
                receipt.ProductGroup,
                cancellationToken),
            body => body,
            cancellationToken);

        if (info.IsFailure)
            return Result.Failure<bool>(info.Error);

        var parsed = GisMtReceiptStatusInfo.Parse(info.Value);
        if (parsed.IsFailure)
            return Result.Failure<bool>(parsed.Error);

        GisMtReceiptRules.ApplyStatus(receipt, parsed.Value, utcNow);

        // Статус сохраняется первым: карточка покажет отказ, даже если вернуть коды не удалось.
        if (!await _receipts.Save(receipt))
            return Result.Failure<bool>("ошибка сохранения статуса акта");

        return GisMtCrptStatus.IsFailed(parsed.Value.Status)
            ? ReleaseResult(await ReleaseMarks(organization, receipt, cancellationToken))
            : Result.Success(true);
    }

    private static Result<bool> ReleaseResult(Result released) =>
        released.IsFailure ? Result.Failure<bool>(released.Error) : Result.Success(true);

    /// <summary>
    /// Отправляет черновик акта сразу, не дожидаясь расписания. Тот же путь, что у прохода:
    /// подпись, документ в Честном знаке и пометка «списана». Статус акта после отказа остаётся `error`.
    /// </summary>
    public async Task<Result> SendDraft(
        OrganizationEntity organization,
        GisMtReceiptEntity receipt,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        if (!GisMtReceiptRules.CanSend(receipt))
            return Result.Failure($"Акт уже не черновик: {GisMtReceiptStatus.Label(receipt.Status)}");

        var sent = await Send(organization, receipt, utcNow, cancellationToken);
        if (sent.IsFailure)
            _logger.LogWarning(
                "ГИС МТ: акт {ReceiptId} организации {Inn} не отправлен: {Error}",
                receipt.Id,
                organization.Inn,
                sent.Error);

        return sent.IsSuccess ? Result.Success() : Result.Failure(sent.Error);
    }

    /// <summary>
    /// Возвращает акт с ошибкой в черновик, чтобы отправить его ещё раз вручную.
    /// Отправка могла оборваться после ответа Честного знака, поэтому повтор — решение человека.
    /// </summary>
    public async Task<Result> ReturnToDraft(GisMtReceiptEntity receipt)
    {
        if (!GisMtReceiptRules.CanReturn(receipt))
            return Result.Failure($"Акт не в статусе ошибки: {GisMtReceiptStatus.Label(receipt.Status)}");

        GisMtReceiptRules.Return(receipt);

        return await _receipts.Save(receipt)
            ? Result.Success()
            : Result.Failure("ошибка сохранения статуса акта");
    }

    /// <summary>
    /// Дописывает акт, который Честный знак уже принял: статус `sent` и пометка «списана».
    /// Повторной отправки нет: документ создан, второй на те же коды отправлять нельзя.
    /// </summary>
    public async Task<Result> Finish(GisMtReceiptEntity receipt)
    {
        if (!GisMtReceiptRules.CanFinish(receipt))
            return Result.Failure($"Акт не ждёт дописывания: {GisMtReceiptStatus.Label(receipt.Status)}");

        GisMtReceiptRules.Complete(receipt, receipt.GisMtDocumentId);
        if (!await _receipts.Save(receipt))
            return Result.Failure("ошибка сохранения статуса акта");

        var marked = await MarkSold(receipt, MarkIds(receipt));
        return marked.IsSuccess ? Result.Success() : Result.Failure(marked.Error);
    }

    /// <summary>
    /// Дописывает акты, отправка которых прервалась остановкой процесса: с идентификатором документа
    /// акт становится отправленным, и марки получают пометку «списана»; без идентификатора — ошибкой.
    /// </summary>
    public async Task<Result> Recover(OrganizationEntity organization, CancellationToken cancellationToken = default)
    {
        var sending = await _receipts.Sending(organization.Inn);
        if (sending.IsFailure)
            return Result.Failure(sending.Error);

        var errors = new List<string>();

        foreach (var receipt in sending.Value)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            if (string.IsNullOrEmpty(receipt.GisMtDocumentId))
            {
                GisMtReceiptRules.Fail(receipt, InterruptedError);
                if (!await _receipts.Save(receipt))
                    errors.Add($"акт {receipt.Id}: ошибка сохранения статуса акта");

                continue;
            }

            var finished = await Finish(receipt);
            if (finished.IsFailure)
                errors.Add($"акт {receipt.Id}: {finished.Error}");
        }

        cancellationToken.ThrowIfCancellationRequested();

        return errors.Count == 0 ? Result.Success() : Result.Failure(string.Join("; ", errors));
    }

    /// <summary>
    /// Заменяет черновики текущим подбором. Код черновика не блокирует новую строку:
    /// старый акт той же группы получает новый список. Акт, которому строк не досталось,
    /// закрывается, чтобы ночной проход не отправил вчерашний состав.
    /// </summary>
    private async Task<Result<DraftPlacement>> ReplaceDrafts(
        string organisationInn,
        List<GisMtReceiptEntity> formed,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var drafts = await _receipts.Drafts(organisationInn);
        if (drafts.IsFailure)
            return Result.Failure<DraftPlacement>(drafts.Error);

        var unused = drafts.Value.ToList();
        var placed = new List<GisMtReceiptEntity>();
        var errors = new List<string>();

        foreach (var receipt in formed)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            var old = unused.FirstOrDefault(draft =>
                string.Equals(draft.ProductGroup, receipt.ProductGroup, StringComparison.Ordinal));
            var target = receipt;

            if (old != null)
            {
                unused.Remove(old);
                old.Lines = receipt.Lines.ToList();
                old.ProductGroupId = receipt.ProductGroupId;
                old.UpdatedAt = utcNow;
                old.Error = string.Empty;
                target = old;
            }

            if (!await _receipts.Save(target))
            {
                errors.Add($"акт {target.Id}: ошибка сохранения в CouchDB");
                continue;
            }

            placed.Add(target);
        }

        var replacedGroups = formed
            .Select(receipt => receipt.ProductGroup)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var leftover in unused)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            if (!replacedGroups.Contains(leftover.ProductGroup))
                continue;

            GisMtReceiptRules.Fail(leftover, DraftEmpty);
            if (!await _receipts.Save(leftover))
                errors.Add($"акт {leftover.Id}: ошибка сохранения в CouchDB");
        }

        return Result.Success(new DraftPlacement(placed, errors));
    }

    private async Task<Result<List<Domain.GisMt.Entity.GisMtMarkEntity>>> ReadExpired(
        string organisationInn,
        DateTime utcNow,
        int lineLimit)
    {
        var all = new List<Domain.GisMt.Entity.GisMtMarkEntity>();
        DateTime? afterExpire = null;
        string? afterId = null;

        while (true)
        {
            var page = await _marks.ExpiredUnsold(organisationInn, utcNow, lineLimit, afterExpire, afterId);
            if (page.IsFailure)
                return page;

            if (page.Value.Count == 0)
                break;

            all.AddRange(page.Value);

            if (page.Value.Count < lineLimit)
                break;

            var last = page.Value[^1];
            afterExpire = last.ExpireDate;
            afterId = last.Id;
        }

        return Result.Success(all);
    }

    /// <summary>
    /// Что осталось от подбора после сверки с оборотом: коды, которые можно отправить,
    /// и коды, которые Честный знак выбывшими уже не считает.
    /// </summary>
    private sealed record StockSelection(
        List<Domain.GisMt.Entity.GisMtMarkEntity> Kept,
        HashSet<string> Gone,
        int PackagesRemoved);

    /// <summary>
    /// Черновики после пересборки и тексты, которые не остановили проход.
    /// </summary>
    private sealed record DraftPlacement(List<GisMtReceiptEntity> Drafts, List<string> Errors);

    /// <summary>
    /// Оставляет коды, которые Честный знак готов принять. Сверка идёт по `cises/info`, а не по
    /// локальным остаткам: они могли устареть или вовсе не знать кода, и тогда акт напрасно пустел
    /// с текстом «все марки выбыли». Код не в обороте, проданный не владельцем или с недопустимым
    /// статусом отклоняет документ целиком, поэтому в акт он не попадает.
    /// Здесь же убирается упаковка, вложения которой тоже в подборе: Честный знак раскрывает упаковку
    /// и считает её вложение повтором, из-за чего акт отклоняется с ошибкой «Код идентификации
    /// не уникален в документе». Упаковка без вложений в подборе остаётся — она выбывает целиком.
    /// Отказ `cises/info` не останавливает списание: группа проверяется по локальным остаткам
    /// и идёт без проверки упаковок, с предупреждением в логе.
    /// </summary>
    private async Task<Result<StockSelection>> SelectSendable(
        OrganizationEntity organization,
        List<Domain.GisMt.Entity.GisMtMarkEntity> marks,
        CancellationToken cancellationToken)
    {
        var token = _applicationState.TrueApiToken(organization.Inn).Token;
        if (string.IsNullOrWhiteSpace(token))
        {
            _logger.LogWarning("ГИС МТ: нет Bearer-токена, коды в обороте не проверены");

            return Result.Success(new StockSelection(
                marks,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                0));
        }

        var facts = new Dictionary<string, GisMtCisInfo>(StringComparer.OrdinalIgnoreCase);
        var checkedCodes = new List<string>();
        var uncheckedCodes = new List<string>();

        foreach (var group in marks.GroupBy(mark => mark.ProductGroup, StringComparer.Ordinal))
        {
            var codes = Codes(group);
            if (codes.Count == 0)
                continue;

            var found = await ReadFacts(organization, token, group.Key, codes, cancellationToken);
            if (found.IsFailure)
            {
                _logger.LogWarning(
                    "ГИС МТ: статусы кодов группы {Group} не получены, группа проверяется по локальным остаткам: {Error}",
                    group.Key,
                    found.Error);

                uncheckedCodes.AddRange(codes);
                continue;
            }

            checkedCodes.AddRange(codes);

            foreach (var pair in found.Value)
                facts[pair.Key] = pair.Value;
        }

        var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var code in checkedCodes)
        {
            // Кода нет в ответе — Честный знак его не знает: такой строке в документе тоже не место.
            if (!facts.TryGetValue(code, out var info) || !info.InCirculation)
                gone.Add(code);
        }

        if (uncheckedCodes.Count > 0)
        {
            var available = await _marks.AvailableCises(uncheckedCodes);
            if (available.IsFailure)
                return Result.Failure<StockSelection>(available.Error);

            gone.UnionWith(uncheckedCodes.Where(code => !available.Value.Contains(code)));
        }

        var left = marks
            .Where(mark => !gone.Contains(GisMtCisCodes.Normalize(mark.Cis)))
            .ToList();

        if (gone.Count > 0)
            _logger.LogInformation("ГИС МТ: кодов вне оборота {Count}, в документ они не идут", gone.Count);

        var packages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var children = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var contentsUnknown = false;

        foreach (var group in left.GroupBy(mark => mark.ProductGroup, StringComparer.Ordinal))
        {
            var groupPackages = group
                .Select(mark => GisMtCisCodes.Normalize(mark.Cis))
                .Where(code => code.Length > 0
                    && facts.TryGetValue(code, out var info)
                    && IsPackage(info.PackageType))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (groupPackages.Count == 0)
                continue;

            packages.UnionWith(groupPackages);

            var aggregated = await ReadChildren(organization, token, group.Key, groupPackages, cancellationToken);
            if (aggregated.IsFailure)
            {
                // Без вложений нельзя доказать, что упаковка не повторит в акте свои же штучные марки.
                // Оставить её — значит отправить документ, который Честный знак отклонит целиком.
                _logger.LogWarning(
                    "ГИС МТ: вложения упаковок группы {Group} не получены, в акт пойдут только штучные марки: {Error}",
                    group.Key,
                    aggregated.Error);

                contentsUnknown = true;
                continue;
            }

            foreach (var pair in aggregated.Value)
                children[pair.Key] = pair.Value;
        }

        var units = left
            .Select(mark => GisMtCisCodes.Normalize(mark.Cis))
            .Where(code => code.Length > 0 && !packages.Contains(code))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var kept = left
            .Where(mark => contentsUnknown
                ? !packages.Contains(GisMtCisCodes.Normalize(mark.Cis))
                : Keeps(mark, packages, children, units))
            .ToList();

        if (packages.Count > 0 && kept.Count < left.Count)
            _logger.LogInformation(
                "ГИС МТ: из подбора списания убрано упаковок {Count}", left.Count - kept.Count);

        return Result.Success(new StockSelection(kept, gone, left.Count - kept.Count));
    }

    /// <summary>
    /// Упаковка остаётся, если ни одно её вложение не попало в подбор: иначе её раскрытие повторит коды.
    /// Упаковка без вложений в ответе раскрывать нечего, поэтому она тоже остаётся.
    /// </summary>
    private static bool Keeps(
        Domain.GisMt.Entity.GisMtMarkEntity mark,
        HashSet<string> packages,
        Dictionary<string, HashSet<string>> children,
        HashSet<string> units)
    {
        var code = GisMtCisCodes.Normalize(mark.Cis);

        if (code.Length == 0 || !packages.Contains(code))
            return true;

        return !children.TryGetValue(code, out var inner) || !inner.Overlaps(units);
    }

    private static List<string> Codes(IEnumerable<Domain.GisMt.Entity.GisMtMarkEntity> marks) =>
        marks
            .Select(mark => GisMtCisCodes.Normalize(mark.Cis))
            .Where(code => code.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Сведения о кодах пачки из `cises/info`: статус, признак выбытия от невладельца и тип упаковки.
    /// Ключ — код без криптохвоста: ответ называет его и в `cis`, и в `requestedCis`.
    /// </summary>
    private async Task<Result<Dictionary<string, GisMtCisInfo>>> ReadFacts(
        OrganizationEntity organization,
        string token,
        string productGroup,
        List<string> codes,
        CancellationToken cancellationToken)
    {
        var info = await Tracked(
            organization,
            "cises/info",
            $"pg={productGroup}; count={codes.Count}",
            () => _client.CisesInfo(token, codes, productGroup, cancellationToken),
            bodies => string.Join(string.Empty, bodies),
            cancellationToken);

        if (info.IsFailure)
            return Result.Failure<Dictionary<string, GisMtCisInfo>>(info.Error);

        var facts = new Dictionary<string, GisMtCisInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (var body in info.Value)
        {
            var parsed = GisMtCisInfoParser.ParseCisInfo(body);
            if (parsed.IsFailure)
                return Result.Failure<Dictionary<string, GisMtCisInfo>>($"cises/info: {parsed.Error}");

            foreach (var item in parsed.Value)
            {
                AddFact(facts, item.Cis, item);
                AddFact(facts, item.RequestedCis, item);
            }
        }

        return Result.Success(facts);
    }

    private static void AddFact(Dictionary<string, GisMtCisInfo> facts, string code, GisMtCisInfo info)
    {
        var normalized = GisMtCisCodes.Normalize(code);
        if (normalized.Length > 0)
            facts[normalized] = info;
    }

    private async Task<Result<Dictionary<string, HashSet<string>>>> ReadChildren(
        OrganizationEntity organization,
        string token,
        string productGroup,
        HashSet<string> packages,
        CancellationToken cancellationToken)
    {
        var bodies = await Tracked(
            organization,
            "cises/aggregated/list",
            $"pg={productGroup}; count={packages.Count}",
            () => _client.AggregatedList(token, packages.ToList(), productGroup, cancellationToken),
            value => string.Join(string.Empty, value),
            cancellationToken);

        if (bodies.IsFailure)
            return Result.Failure<Dictionary<string, HashSet<string>>>(bodies.Error);

        var children = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var body in bodies.Value)
        {
            var parsed = GisMtCisAggregationParser.Parse(body);
            if (parsed.IsFailure)
                return Result.Failure<Dictionary<string, HashSet<string>>>(parsed.Error);

            foreach (var pair in parsed.Value)
                children[pair.Key] = pair.Value;
        }

        return Result.Success(children);
    }

    /// <summary>
    /// Тип `UNIT` — штучная марка. Пустой тип не даёт права выбросить код из акта,
    /// поэтому неизвестный тип считается штучной маркой.
    /// </summary>
    private static bool IsPackage(string packageType) =>
        !string.IsNullOrWhiteSpace(packageType)
        && !string.Equals(packageType.Trim(), "UNIT", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Сколько строк убрано из акта и не осталось ли в нём ни одного кода для отправки.
    /// </summary>
    private readonly record struct LineCheck(int Removed, bool AllGone);

    /// <summary>
    /// Приводит строки акта к тому, что Честный знак готов принять: убирает коды не в обороте,
    /// повторы и упаковки, вложения которых тоже в акте. Иначе Честный знак отклонит документ
    /// целиком из-за одной такой строки. Когда не остаётся ни одного кода, строки акта не затираются:
    /// по ним видно, что списывали, а пустой акт ничего не объясняет.
    /// </summary>
    private async Task<Result<LineCheck>> RefreshLines(
        OrganizationEntity organization,
        GisMtReceiptEntity receipt,
        CancellationToken cancellationToken)
    {
        if (receipt.Lines.Count == 0)
            return Result.Success(new LineCheck(0, false));

        var marks = receipt.Lines
            .Select(line => new Domain.GisMt.Entity.GisMtMarkEntity
            {
                Cis = line.Cis,
                ProductGroup = receipt.ProductGroup
            })
            .ToList();

        var selection = await SelectSendable(organization, marks, cancellationToken);
        if (selection.IsFailure)
            return Result.Failure<LineCheck>(selection.Error);

        var codes = selection.Value.Kept
            .Select(mark => GisMtCisCodes.Normalize(mark.Cis))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var kept = receipt.Lines
            .Where(line => codes.Contains(GisMtCisCodes.Normalize(line.Cis)))
            .ToList();

        var removed = receipt.Lines.Count - kept.Count;

        if (removed == 0)
            return Result.Success(new LineCheck(0, false));

        var allGone = kept.Count == 0;

        if (!allGone)
            receipt.Lines = kept;

        _logger.LogInformation(
            "ГИС МТ: из акта {ReceiptId} убрано строк {Count}: коды не в обороте или повторяются",
            receipt.Id,
            removed);

        return Result.Success(new LineCheck(removed, allGone));
    }

    private async Task<Result<int>> Send(
        OrganizationEntity organization,
        GisMtReceiptEntity receipt,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var token = _applicationState.TrueApiToken(organization.Inn).Token;
        if (string.IsNullOrWhiteSpace(token))
        {
            GisMtReceiptRules.Fail(receipt, "Нет Bearer-токена True API");
            if (!await _receipts.Save(receipt))
                return Result.Failure<int>("ошибка сохранения статуса акта");

            return Result.Failure<int>("Нет Bearer-токена True API");
        }

        var refreshed = await RefreshLines(organization, receipt, cancellationToken);
        if (refreshed.IsFailure)
            return Result.Failure<int>(refreshed.Error);

        if (receipt.Lines.Count == 0 || refreshed.Value.AllGone)
        {
            GisMtReceiptRules.Fail(receipt, AllMarksGone);

            if (!await _receipts.Save(receipt))
                return Result.Failure<int>("ошибка сохранения статуса акта");

            return Result.Failure<int>(AllMarksGone);
        }

        if (refreshed.Value.Removed > 0 && !await _receipts.Save(receipt))
            return Result.Failure<int>("ошибка сохранения строк акта");

        var markIds = GisMtReceiptRules.BeginSend(receipt);
        if (!await _receipts.Save(receipt))
            return Result.Failure<int>("ошибка сохранения статуса акта");

        var settings = organization.TrueApiIntegrationSettings ?? new();
        var body = GisMtReceiptBody.Build(receipt, organization, utcNow);

        Result<string> created;

        try
        {
            var signature = await _signer.Sign(
                settings.DigitalSignature ?? string.Empty,
                settings.Password ?? string.Empty,
                body,
                cancellationToken);

            if (signature.IsFailure)
            {
                await Remember(
                    organization,
                    "lk/documents/create",
                    $"pg={receipt.ProductGroup}; lines={receipt.Lines.Count}",
                    body,
                    string.Empty,
                    signature.Error,
                    completed: false);
                return await Revert(receipt, signature.Error);
            }

            created = await _client.CreateReceipt(
                token,
                receipt.ProductGroup,
                body,
                signature.Value,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await Revert(receipt, InterruptedError);
            throw;
        }

        var error = created.IsFailure ? GisMtHttpError.Text(created.Error) : string.Empty;

        await Remember(
            organization,
            "lk/documents/create",
            $"pg={receipt.ProductGroup}; lines={receipt.Lines.Count}",
            body,
            created.IsSuccess ? created.Value : GisMtHttpError.Body(created.Error),
            error,
            created.IsSuccess);

        if (created.IsFailure)
            return await Revert(receipt, error);

        // Идентификатор документа ложится на акт до статуса `sent`: если запись `sent` не удалась,
        // следующий старт допишет акт по нему и второй раз в Честный знак не отправит.
        receipt.GisMtDocumentId = created.Value;
        if (!await _receipts.Save(receipt))
            return Result.Failure<int>("ошибка сохранения статуса акта");

        GisMtReceiptRules.Complete(receipt, created.Value);
        if (!await _receipts.Save(receipt))
            return Result.Failure<int>("ошибка сохранения статуса акта");

        _logger.LogInformation(
            "ГИС МТ: акт {ReceiptId} организации {Inn} отправлен, документ {DocumentId}, марок {Marks}",
            receipt.Id,
            organization.Inn,
            created.Value,
            receipt.Lines.Count);

        return await MarkSold(receipt, markIds);
    }

    /// <summary>
    /// Пометка «списана» ставится только после сохранения акта отправленным. Отмечаются все марки,
    /// которые нашлись: одна несуществующая не должна оставлять без пометки остальные. Если пометки
    /// не легли, акт возвращается в отправляемый — коды остаются занятыми, а причина видна в карточке.
    /// </summary>
    private async Task<Result<int>> MarkSold(GisMtReceiptEntity receipt, IReadOnlyCollection<string> markIds)
    {
        var errors = new List<string>();
        var marked = 0;

        foreach (var markId in markIds)
        {
            var changed = await _marks.ChangeState(markId, true);
            if (changed.IsFailure)
            {
                errors.Add(changed.Error);

                continue;
            }

            marked++;
        }

        if (errors.Count == 0)
            return Result.Success(marked);

        var error = GisMtReceiptRules.Shorten(string.Join("; ", errors));
        receipt.Status = GisMtReceiptStatus.Sending;
        receipt.Error = error;
        await _receipts.Save(receipt);

        _logger.LogWarning(
            "ГИС МТ: пометка «списана» по акту {ReceiptId} не легла для {Failed} из {Total} марок: {Error}",
            receipt.Id,
            errors.Count,
            markIds.Count,
            error);

        return Result.Failure<int>(error);
    }

    /// <summary>
    /// Возвращает марки отказанного акта в остаток: пометка снимается со всех найденных марок,
    /// одна пропавшая не должна оставлять остальные списанными. Коды, которые Честный знак уже
    /// вывел из оборота, остаются списанными: иначе они попадут в следующий документ и снова
    /// получат отказ «Недопустимый статус кода идентификации». Пока снять пометку не удалось,
    /// акт остаётся с флагом «марки не возвращены», и следующий проход повторит возврат.
    /// </summary>
    private async Task<Result> ReleaseMarks(
        OrganizationEntity organization,
        GisMtReceiptEntity receipt,
        CancellationToken cancellationToken)
    {
        var facts = await ReadActFacts(organization, receipt, cancellationToken);
        var errors = new List<string>();

        foreach (var line in receipt.Lines)
        {
            var code = GisMtCisCodes.Normalize(line.Cis);
            var withdrawn = facts.IsSuccess
                && (!facts.Value.TryGetValue(code, out var info) || !info.InCirculation);

            var changed = await _marks.ChangeState(GisMtReceiptRules.MarkId(line), withdrawn);
            if (changed.IsFailure)
                errors.Add(changed.Error);
        }

        receipt.GisMtMarksReleased = errors.Count == 0;

        if (!await _receipts.Save(receipt))
            return Result.Failure("ошибка сохранения статуса акта");

        if (errors.Count == 0)
            return Result.Success();

        var error = GisMtReceiptRules.Shorten(string.Join("; ", errors));
        _logger.LogWarning(
            "ГИС МТ: марки акта {ReceiptId} не возвращены в остаток: {Error}",
            receipt.Id,
            error);

        return Result.Failure($"пометка «списана» не снята: {error}");
    }

    /// <summary>
    /// Статусы кодов акта из `cises/info`. Отказ чтения не мешает возврату: тогда снимаются все
    /// пометки, как раньше, — вернуть лишний код в остаток безопаснее, чем оставить его списанным.
    /// </summary>
    private async Task<Result<Dictionary<string, GisMtCisInfo>>> ReadActFacts(
        OrganizationEntity organization,
        GisMtReceiptEntity receipt,
        CancellationToken cancellationToken)
    {
        var token = _applicationState.TrueApiToken(organization.Inn).Token;
        if (string.IsNullOrWhiteSpace(token))
            return Result.Failure<Dictionary<string, GisMtCisInfo>>("Нет Bearer-токена True API");

        var codes = receipt.Lines
            .Select(line => GisMtCisCodes.Normalize(line.Cis))
            .Where(code => code.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (codes.Count == 0)
            return Result.Success(new Dictionary<string, GisMtCisInfo>(StringComparer.OrdinalIgnoreCase));

        var facts = await ReadFacts(organization, token, receipt.ProductGroup, codes, cancellationToken);
        if (facts.IsFailure)
            _logger.LogWarning(
                "ГИС МТ: статусы кодов акта {ReceiptId} не получены, пометка снимается со всех марок: {Error}",
                receipt.Id,
                facts.Error);

        return facts;
    }

    /// <summary>
    /// Ошибка отправки оставляет акт со статусом ошибки: к этому моменту пометка «списана» не ставится.
    /// </summary>
    private async Task<Result<int>> Revert(GisMtReceiptEntity receipt, string error)
    {
        GisMtReceiptRules.Fail(receipt, error);

        if (!await _receipts.Save(receipt))
            return Result.Failure<int>("ошибка сохранения статуса акта");

        return Result.Failure<int>(error);
    }

    private static List<string> MarkIds(GisMtReceiptEntity receipt) =>
        receipt.Lines.Select(GisMtReceiptRules.MarkId).ToList();

    /// <summary>
    /// Вызов True API с записью в журнал: в отчёт идёт короткий текст ошибки, тело ответа остаётся в записи.
    /// </summary>
    private async Task<Result<T>> Tracked<T>(
        OrganizationEntity organization,
        string method,
        string parameters,
        Func<Task<Result<T>>> call,
        Func<T, string> describe,
        CancellationToken cancellationToken)
    {
        var result = await call();

        var entry = GisMtRequestEntity.From(
            method,
            parameters,
            organization.Inn,
            result.IsSuccess,
            result.IsFailure ? GisMtHttpError.Text(result.Error) : string.Empty,
            requestBody: parameters,
            responseBody: result.IsSuccess ? describe(result.Value) : GisMtHttpError.Body(result.Error),
            DateTimeOffset.UtcNow);

        var saved = await _requests.Add(entry);
        if (saved.IsFailure)
            _logger.LogWarning("Журнал ГИС МТ: {Error}", saved.Error);

        return result.IsFailure ? Result.Failure<T>(GisMtHttpError.Text(result.Error)) : result;
    }

    private async Task Remember(
        OrganizationEntity organization,
        string method,
        string parameters,
        string requestBody,
        string responseBody,
        string error,
        bool completed)
    {
        var entry = GisMtRequestEntity.From(
            method,
            parameters,
            organization.Inn,
            completed,
            error,
            requestBody,
            responseBody,
            DateTimeOffset.UtcNow);

        var saved = await _requests.Add(entry);
        if (saved.IsFailure)
            _logger.LogWarning("Журнал ГИС МТ: {Error}", saved.Error);
    }
}
