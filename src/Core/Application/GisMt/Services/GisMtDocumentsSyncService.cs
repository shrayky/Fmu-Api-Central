using System.Text.Json;
using System.Text.RegularExpressions;
using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.Attributes;
using Domain.Entitys.Organization;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Application.GisMt.Services;

/// <summary>
/// Загружает входящие УПД и УКД из True API по уже сохранённым товарным группам организации.
/// Каждый вызов Честного знака попадает в журнал запросов.
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtDocumentsSyncService(
    IGisMtTrueApiClient client,
    IGisMtDocumentRepository documents,
    IGisMtMarkRepository marks,
    IGisMtRequestRepository requests,
    IApplicationState applicationState,
    ILogger<GisMtDocumentsSyncService> logger)
{
    public const int CleanupBatch = 1000;

    public static readonly string[] DocumentTypes =
    [
        "UNIVERSAL_TRANSFER_DOCUMENT",
        "UNIVERSAL_TRANSFER_DOCUMENT_FIX",
        "UNIVERSAL_CORRECTION_DOCUMENT",
        "UNIVERSAL_CORRECTION_DOCUMENT_FIX"
    ];

    private static readonly Regex CisPattern = new(
        @"^[0-9A-Za-z!""%&'()*+,\-./:;<=>?_]{18,74}$",
        RegexOptions.Compiled);

    private static readonly HashSet<string> CisPropertyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cis", "cis_list", "cises", "cisesList", "uit_code", "uitCode", "ki", "km", "codes", "code"
    };

    private readonly IGisMtTrueApiClient _client = client;
    private readonly IGisMtDocumentRepository _documents = documents;
    private readonly IGisMtMarkRepository _marks = marks;
    private readonly IGisMtRequestRepository _requests = requests;
    private readonly IApplicationState _applicationState = applicationState;
    private readonly ILogger<GisMtDocumentsSyncService> _logger = logger;

    /// <summary>
    /// Проход по открытым группам. Первая ошибка списка или карточки документа останавливает остальные группы.
    /// Шаги прохода уходят в progress: по ним видно, сколько документов уже загружено.
    /// </summary>
    public async Task<Result<GisMtSyncReport>> Sync(
        OrganizationEntity organization,
        DateTime utcNow,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var token = _applicationState.TrueApiToken(organization.Inn).Token;
        if (string.IsNullOrWhiteSpace(token))
            return Result.Failure<GisMtSyncReport>("Нет Bearer-токена True API");

        var groups = ProductGroups(organization);
        if (groups.Count == 0)
            return Result.Failure<GisMtSyncReport>("Нет открытых товарных групп");

        var settings = organization.GisMtSettings ?? new OrganizationGisMtSettings();
        settings.Normalize();

        var dateFrom = utcNow.Date.AddDays(1 - settings.DocumentsSyncDays);
        var report = new GisMtSyncReport();
        var errors = new List<string>();

        foreach (var group in groups)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            var loaded = await SyncGroup(organization, token, group, dateFrom, utcNow, utcNow, cancellationToken);

            if (loaded.IsFailure)
            {
                errors.Add($"pg={group}: {loaded.Error}");
                break;
            }

            report.DocumentsLoaded += loaded.Value.DocumentsLoaded;
            report.MarksSaved += loaded.Value.MarksSaved;
            errors.AddRange(loaded.Value.Errors);

            progress?.Invoke($"группа {group}: документов {report.DocumentsLoaded}, марок {report.MarksSaved}");
        }

        if (errors.Count == 0)
        {
            var cleanup = await Cleanup(organization, settings.MarkRetentionDays, utcNow, cancellationToken);
            if (!string.IsNullOrEmpty(cleanup))
                errors.Add(cleanup);
        }

        report.Error = string.Join("; ", errors);
        return Result.Success(report);
    }

    private async Task<Result<GroupProgress>> SyncGroup(
        OrganizationEntity organization,
        string token,
        string productGroup,
        DateTime dateFrom,
        DateTime dateTo,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var progress = new GroupProgress();
        string? did = null;
        string? orderedColumnValue = null;

        while (!cancellationToken.IsCancellationRequested)
        {
            var listed = await Tracked(
                organization,
                "doc/list",
                $"pg={productGroup}; from={dateFrom:O}; to={dateTo:O}",
                () => _client.DocumentList(
                    token, productGroup, organization.Inn, dateFrom, dateTo, DocumentTypes, did, orderedColumnValue, cancellationToken),
                body => body,
                cancellationToken);

            if (listed.IsFailure)
                return Result.Failure<GroupProgress>(listed.Error);

            var page = GisMtDocPage.Parse(listed.Value);
            if (page.IsFailure)
                return Result.Failure<GroupProgress>(page.Error);

            foreach (var item in page.Value.Items.Where(item => item.Input))
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                var stored = await _documents.Get(item.Number);
                if (stored.IsFailure)
                    return Result.Failure<GroupProgress>(stored.Error);

                if (stored.Value is not null && !string.IsNullOrWhiteSpace(stored.Value.Body))
                    continue;

                var processed = await ProcessDocument(
                    organization, token, productGroup, item, utcNow, cancellationToken);

                if (processed.IsFailure)
                    return Result.Failure<GroupProgress>($"{item.Number}: {processed.Error}");

                progress.DocumentsLoaded++;
                progress.MarksSaved += processed.Value;
            }

            if (!page.Value.NextPage || page.Value.Items.Count == 0)
                break;

            var last = page.Value.Items[^1];
            did = last.Number;
            orderedColumnValue = (last.DocDate ?? last.ReceivedAt ?? dateFrom)
                .ToUniversalTime()
                .ToString("yyyy-MM-ddTHH:mm:ss.fff'Z'");
        }

        return Result.Success(progress);
    }

    private async Task<Result<int>> ProcessDocument(
        OrganizationEntity organization,
        string token,
        string productGroup,
        GisMtDocItem item,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var info = await Tracked(
            organization,
            "doc/info",
            $"id={item.Number}; pg={productGroup}",
            () => _client.DocumentInfo(token, item.Number, productGroup, cancellationToken),
            body => body,
            cancellationToken);

        if (info.IsFailure)
            return Result.Failure<int>(info.Error);

        var cises = ExtractCises(info.Value);
        if (cises.IsFailure)
            return Result.Failure<int>(cises.Error);

        var codes = cises.Value;
        var marksSaved = 0;

        if (codes.Count == 0)
        {
            _logger.LogWarning("Документ {Number}: в ответе doc/info нет кодов маркировки", item.Number);
        }
        else
        {
            var cisInfo = await Tracked(
                organization,
                "cises/info",
                $"doc={item.Number}; count={codes.Count}",
                () => _client.CisesInfo(token, codes, productGroup, cancellationToken),
                bodies => string.Join(string.Empty, bodies),
                cancellationToken);

            if (cisInfo.IsFailure)
                return Result.Failure<int>(cisInfo.Error);

            var cis = new List<GisMtCisInfo>();

            foreach (var body in cisInfo.Value)
            {
                var parsed = GisMtCisInfoParser.ParseCisInfo(body);
                if (parsed.IsFailure)
                    return Result.Failure<int>($"cises/info: {parsed.Error}");

                cis.AddRange(parsed.Value);
            }

            var entities = cis
                .Select(found => GisMtMarkFactory.FromCisInfo(found, organization.Inn, item.Number, utcNow))
                .Where(mark => !string.IsNullOrEmpty(mark.Id))
                .GroupBy(mark => mark.Id)
                .Select(group => group.Last())
                .ToList();

            if (entities.Count > 0)
            {
                if (!await _marks.SaveRange(entities))
                    return Result.Failure<int>("Ошибка сохранения марок в SQLite (gismt-marks.db)");

                marksSaved = entities.Count;
            }
        }

        var document = new GisMtDocumentEntity
        {
            Id = item.Number,
            Number = item.Number,
            DocDate = item.DocDate ?? utcNow,
            Type = item.Type,
            Status = item.Status,
            SenderInn = item.SenderInn,
            ReceiverInn = string.IsNullOrWhiteSpace(item.ReceiverInn) ? organization.Inn : item.ReceiverInn,
            ProductGroup = string.IsNullOrWhiteSpace(item.ProductGroup) ? productGroup : item.ProductGroup,
            OrganisationInn = organization.Inn,
            MarksCount = marksSaved,
            LoadedAt = utcNow,
            Body = info.Value
        };

        if (!await _documents.Save(document))
            return Result.Failure<int>("Ошибка сохранения документа в CouchDB");

        return Result.Success(marksSaved);
    }

    private async Task<string?> Cleanup(
        OrganizationEntity organization,
        int retentionDays,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var olderThan = utcNow.AddDays(-Math.Max(retentionDays, 1));

        while (!cancellationToken.IsCancellationRequested)
        {
            var loaded = await _marks.GetForCleanup(organization.Inn, olderThan, CleanupBatch);
            if (loaded.IsFailure)
                return loaded.Error;

            var candidates = loaded.Value;
            foreach (var mark in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!string.Equals(mark.OrganisationInn, organization.Inn, StringComparison.Ordinal))
                    continue;

                if (!GisMtMarkRetention.OutOfCirculation(mark))
                    continue;

                if (!await _marks.Delete(mark.Id))
                    return "Не удалось удалить марку";
            }

            if (candidates.Count < CleanupBatch)
                break;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return null;
    }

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

        // В отчёт, фоновую задачу и описание статуса идёт короткий текст: тело ответа остаётся в журнале.
        return result.IsFailure
            ? Result.Failure<T>(GisMtHttpError.Text(result.Error))
            : result;
    }

    private static List<string> ProductGroups(OrganizationEntity organization) =>
        (organization.GisMtProductGroups ?? [])
            .Select(group => group.Name ?? string.Empty)
            .Select(name => name.Trim())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Коды маркировки из ответа doc/info. Не-JSON — отказ: иначе документ сохранится без марок,
    /// и следующий проход уже не станет его перечитывать.
    /// </summary>
    private static Result<List<string>> ExtractCises(string body)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(body))
            return Result.Failure<List<string>>("doc/info вернул пустое тело");

        try
        {
            using var document = JsonDocument.Parse(body);
            CollectCises(document.RootElement, result);
        }
        catch (JsonException)
        {
            return Result.Failure<List<string>>("doc/info вернул не JSON");
        }

        return Result.Success(result.ToList());
    }

    private static void CollectCises(JsonElement element, HashSet<string> result)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (CisPropertyNames.Contains(property.Name))
                        CollectCisValues(property.Value, result);
                    else
                        CollectCises(property.Value, result);
                }
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    CollectCises(item, result);
                break;
        }
    }

    private static void CollectCisValues(JsonElement element, HashSet<string> result)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                var value = (element.GetString() ?? string.Empty).Trim().Trim('(', ')');
                // Код ОСУ — GTIN и количество, не КИ: cises/info отвечает 404 на всю пачку.
                if (value.Length is >= 18 and <= 74 && CisPattern.IsMatch(value) && !GisMtOsuCodes.Is(value))
                    result.Add(value);
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                    CollectCisValues(item, result);
                break;

            case JsonValueKind.Object:
                CollectCises(element, result);
                break;
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() ?? string.Empty
            : string.Empty;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && (value.ValueKind == JsonValueKind.True
            || (value.ValueKind == JsonValueKind.String
                && bool.TryParse(value.GetString(), out var flag)
                && flag));

    private static DateTime? Moment(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            return null;

        return DateTime.TryParse(value.GetString(), out var parsed)
            ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc)
            : null;
    }

    private sealed class GroupProgress
    {
        public int DocumentsLoaded { get; set; }

        public int MarksSaved { get; set; }

        public List<string> Errors { get; } = [];
    }

    private sealed class GisMtDocItem
    {
        public string Number { get; init; } = string.Empty;

        public DateTime? DocDate { get; init; }

        public DateTime? ReceivedAt { get; init; }

        public string Type { get; init; } = string.Empty;

        public string Status { get; init; } = string.Empty;

        public string SenderInn { get; init; } = string.Empty;

        public string ReceiverInn { get; init; } = string.Empty;

        public bool Input { get; init; }

        public string ProductGroup { get; init; } = string.Empty;
    }

    private sealed class GisMtDocPage
    {
        public List<GisMtDocItem> Items { get; init; } = [];

        public bool NextPage { get; init; }

        public static Result<GisMtDocPage> Parse(string body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return Result.Failure<GisMtDocPage>("doc/list вернул пустое тело");

            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return Result.Failure<GisMtDocPage>("doc/list вернул не объект");

                if (!root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
                    return Result.Failure<GisMtDocPage>("doc/list вернул объект без массива results");

                var items = new List<GisMtDocItem>();
                foreach (var item in results.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                        continue;

                    items.Add(new GisMtDocItem
                    {
                        Number = Text(item, "number"),
                        DocDate = Moment(item, "docDate"),
                        ReceivedAt = Moment(item, "receivedAt"),
                        Type = Text(item, "type"),
                        Status = Text(item, "status"),
                        SenderInn = Text(item, "senderInn"),
                        ReceiverInn = Text(item, "receiverInn"),
                        Input = Flag(item, "input"),
                        ProductGroup = Text(item, "productGroup")
                    });
                }

                return Result.Success(new GisMtDocPage
                {
                    Items = items,
                    NextPage = Flag(root, "nextPage")
                });
            }
            catch (JsonException ex)
            {
                return Result.Failure<GisMtDocPage>($"Разбор doc/list: {ex.Message}");
            }
        }
    }
}
