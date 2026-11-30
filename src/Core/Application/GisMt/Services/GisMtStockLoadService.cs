using System.Text.Json;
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
/// Загружает остатки в обороте по сохранённым товарным группам и пополняет общий каталог GTIN.
/// Поиск отдаёт только коды, поэтому сведения о марке берутся из cises/info — там sGTIN, GTIN и срок годности.
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtStockLoadService(
    IGisMtTrueApiClient client,
    IGisMtMarkRepository marks,
    IGtinCatalogRepository catalog,
    IGisMtRequestRepository requests,
    IApplicationState applicationState,
    ILogger<GisMtStockLoadService> logger)
{
    public const string StockSource = "stock";
    public const string IntroducedStatus = "INTRODUCED";

    private const int SearchPageSize = 1000;
    private const int InfoBatchSize = 1000;

    private readonly IGisMtTrueApiClient _client = client;
    private readonly IGisMtMarkRepository _marks = marks;
    private readonly IGtinCatalogRepository _catalog = catalog;
    private readonly IGisMtRequestRepository _requests = requests;
    private readonly IApplicationState _applicationState = applicationState;
    private readonly ILogger<GisMtStockLoadService> _logger = logger;

    /// <summary>
    /// Проход по всем открытым группам: остатки, затем названия новых GTIN.
    /// Шаги прохода уходят в progress: по ним видно, сколько марок уже загружено.
    /// </summary>
    public async Task<Result<GisMtSyncReport>> Load(
        OrganizationEntity organization,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var token = _applicationState.TrueApiToken(organization.Inn).Token;
        if (string.IsNullOrWhiteSpace(token))
            return Result.Failure<GisMtSyncReport>("Нет Bearer-токена True API");

        var groups = ProductGroups(organization);
        if (groups.Count == 0)
            return Result.Failure<GisMtSyncReport>("Нет открытых товарных групп");

        var report = new GisMtSyncReport();
        var errors = new List<string>();
        var gtins = new HashSet<string>(StringComparer.Ordinal);
        var loadedAt = DateTime.UtcNow;
        var loadedGroups = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            var loaded = await LoadGroup(organization, token, group, loadedAt, gtins, cancellationToken);

            if (loaded.IsFailure)
            {
                errors.Add($"pg={group}: {loaded.Error}");
                continue;
            }

            loadedGroups[group] = loaded.Value.Seen;
            report.MarksSaved += loaded.Value.Saved;

            progress?.Invoke($"группа {group}: марок {report.MarksSaved}");
        }

        cancellationToken.ThrowIfCancellationRequested();

        await RefreshMissed(organization, token, loadedAt, loadedGroups, report, errors, progress, cancellationToken);

        await ReleaseSold(organization, token, loadedAt, report, errors, progress, cancellationToken);

        await FillCatalog(organization, gtins, errors, cancellationToken);

        report.Error = string.Join("; ", errors);
        return Result.Success(report);
    }

    /// <summary>
    /// Одна товарная группа: страницы cises/search, затем cises/info пачками и сохранение марок.
    /// </summary>
    private async Task<Result<GroupLoad>> LoadGroup(
        OrganizationEntity organization,
        string token,
        string productGroup,
        DateTime loadedAt,
        HashSet<string> gtins,
        CancellationToken cancellationToken)
    {
        var saved = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? lastEmissionDate = null;
        string? lastSgtin = null;
        var isLastPage = false;

        while (!isLastPage && !cancellationToken.IsCancellationRequested)
        {
            var search = await Tracked(
                organization,
                "cises/search",
                $"pg={productGroup}; status={IntroducedStatus}",
                () => _client.CisesSearch(
                    token, productGroup, IntroducedStatus, SearchPageSize, lastEmissionDate, lastSgtin, cancellationToken),
                cancellationToken);

            if (search.IsFailure)
                return Result.Failure<GroupLoad>(search.Error);

            var page = GisMtCisInfoParser.ParseSearch(search.Value);
            if (page.IsFailure)
                return Result.Failure<GroupLoad>(page.Error);

            isLastPage = page.Value.IsLastPage || page.Value.Items.Count == 0;

            foreach (var item in page.Value.Items)
            {
                if (!string.IsNullOrWhiteSpace(item.Cis))
                    seen.Add(item.Cis.Trim());
                if (!string.IsNullOrWhiteSpace(item.Sgtin))
                    seen.Add(item.Sgtin.Trim());
            }

            var codes = page.Value.Items
                .Select(item => string.IsNullOrWhiteSpace(item.Cis) ? item.Sgtin : item.Cis)
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (codes.Count > 0)
            {
                var info = await Tracked(
                    organization,
                    "cises/info",
                    $"pg={productGroup}; count={codes.Count}",
                    () => _client.CisesInfo(token, codes, productGroup, cancellationToken),
                    cancellationToken);

                if (info.IsFailure)
                    return Result.Failure<GroupLoad>(info.Error);

                var cisInfo = new List<GisMtCisInfo>();

                foreach (var body in info.Value)
                {
                    var parsed = GisMtCisInfoParser.ParseCisInfo(body);
                    if (parsed.IsFailure)
                        return Result.Failure<GroupLoad>(parsed.Error);

                    cisInfo.AddRange(parsed.Value);
                }

                var entities = cisInfo
                    .Select(cis => GisMtMarkFactory.FromCisInfo(cis, organization.Inn, StockSource, loadedAt))
                    .Where(mark => !string.IsNullOrEmpty(mark.Id) && !string.IsNullOrEmpty(mark.Cis))
                    .GroupBy(mark => mark.Id)
                    .Select(items => items.Last())
                    .ToList();

                if (entities.Count > 0)
                {
                    if (!await _marks.SaveRange(entities))
                        return Result.Failure<GroupLoad>("Ошибка сохранения марок в SQLite (gismt-marks.db)");

                    saved += entities.Count;

                    foreach (var gtin in entities.Select(mark => mark.Gtin))
                    {
                        if (!string.IsNullOrWhiteSpace(gtin))
                            gtins.Add(gtin.Trim());
                    }
                }
            }

            if (page.Value.Items.Count > 0)
            {
                var last = page.Value.Items[^1];
                lastEmissionDate = string.IsNullOrWhiteSpace(last.EmissionDate) ? null : last.EmissionDate;
                lastSgtin = string.IsNullOrWhiteSpace(last.Sgtin) ? last.Cis : last.Sgtin;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Result.Success(new GroupLoad(saved, seen));
    }

    /// <summary>
    /// Непроданные INTRODUCED, которых не было в успешном поиске группы.
    /// Поиск отдаёт только коды, ещё числящиеся в обороте, поэтому вышедшие из него сами статус не обновляют.
    /// Сорвавшаяся группа сюда не входит. Списанные марки спрашивает отдельный проход.
    /// </summary>
    private async Task RefreshMissed(
        OrganizationEntity organization,
        string token,
        DateTime loadedAt,
        Dictionary<string, HashSet<string>> loadedGroups,
        GisMtSyncReport report,
        List<string> errors,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        var checkedCount = 0;
        var changed = 0;

        foreach (var (group, seen) in loadedGroups)
        {
            var local = await _marks.UnsoldIntroduced(organization.Inn, group);
            if (local.IsFailure)
            {
                errors.Add(local.Error);
                continue;
            }

            var missed = local.Value
                .Where(mark => !mark.Sold && !WasLoaded(seen, mark))
                .ToList();

            if (missed.Count == 0)
                continue;

            checkedCount += missed.Count;

            foreach (var batch in missed.Chunk(InfoBatchSize))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var codes = batch
                    .Select(Code)
                    .Where(code => code.Length > 0)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                if (codes.Count == 0)
                    continue;

                var info = await Tracked(
                    organization,
                    "cises/info",
                    $"missed; pg={group}; count={codes.Count}",
                    () => _client.CisesInfo(token, codes, group, cancellationToken),
                    cancellationToken);

                if (info.IsFailure)
                {
                    errors.Add(info.Error);
                    continue;
                }

                var facts = new List<GisMtCisInfo>();
                var parsed = true;

                foreach (var body in info.Value)
                {
                    var page = GisMtCisInfoParser.ParseCisInfo(body);
                    if (page.IsFailure)
                    {
                        errors.Add(page.Error);
                        parsed = false;
                        break;
                    }

                    facts.AddRange(page.Value);
                }

                if (!parsed)
                    continue;

                var byCode = new Dictionary<string, GisMtCisInfo>(StringComparer.Ordinal);
                foreach (var fact in facts)
                {
                    Remember(byCode, fact.Cis, fact);
                    Remember(byCode, fact.RequestedCis, fact);
                    Remember(byCode, fact.Sgtin, fact);
                }

                var refreshes = new List<GisMtSoldRefresh>();

                foreach (var mark in batch)
                {
                    var code = Code(mark);
                    if (code.Length == 0 || !byCode.TryGetValue(code, out var fact))
                        continue;

                    if (string.IsNullOrWhiteSpace(fact.Status))
                        continue;

                    refreshes.Add(new GisMtSoldRefresh
                    {
                        Id = mark.Id,
                        Status = fact.Status.Trim(),
                        ExpireDate = fact.ExpireDate ?? mark.ExpireDate,
                        InfoLoadedAt = loadedAt,
                        ClearSold = false
                    });
                }

                if (refreshes.Count == 0)
                    continue;

                var saved = await _marks.RefreshStatus(refreshes);
                if (saved.IsFailure)
                {
                    errors.Add(saved.Error);
                    continue;
                }

                changed += saved.Value;
            }
        }

        report.MarksMissedChecked = checkedCount;
        report.MarksStatusChanged = changed;

        if (checkedCount > 0)
            progress?.Invoke($"не в загрузке {checkedCount}, статус сменён {changed}");
    }

    private static bool WasLoaded(HashSet<string> seen, GisMtMarkEntity mark)
    {
        var code = Code(mark);
        if (code.Length > 0 && seen.Contains(code))
            return true;

        if (!string.IsNullOrWhiteSpace(mark.SGtin) && seen.Contains(mark.SGtin.Trim()))
            return true;

        return !string.IsNullOrWhiteSpace(mark.Id) && seen.Contains(mark.Id);
    }

    private sealed record GroupLoad(int Saved, HashSet<string> Seen);

    /// <summary>
    /// Списанные марки со статусом INTRODUCED поиск остатков не снимает:
    /// повторный INTRODUCED при сохранении страницы пометку оставляет.
    /// Здесь по ним отдельно спрашивается cises/info. Пометка снимается, только если статус не сменился.
    /// </summary>
    private async Task ReleaseSold(
        OrganizationEntity organization,
        string token,
        DateTime loadedAt,
        GisMtSyncReport report,
        List<string> errors,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        var sold = await _marks.SoldIntroduced(organization.Inn);
        if (sold.IsFailure)
        {
            errors.Add(sold.Error);
            return;
        }

        if (sold.Value.Count == 0)
            return;

        report.MarksSoldChecked = sold.Value.Count;
        var cleared = 0;

        foreach (var group in sold.Value.GroupBy(
            mark => mark.ProductGroup ?? string.Empty,
            StringComparer.OrdinalIgnoreCase))
        {
            var productGroup = string.IsNullOrWhiteSpace(group.Key) ? null : group.Key.Trim();

            foreach (var batch in group.Chunk(InfoBatchSize))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var codes = batch
                    .Select(Code)
                    .Where(code => code.Length > 0)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                if (codes.Count == 0)
                    continue;

                var parameters = productGroup is null
                    ? $"sold; count={codes.Count}"
                    : $"sold; pg={productGroup}; count={codes.Count}";

                var info = await Tracked(
                    organization,
                    "cises/info",
                    parameters,
                    () => _client.CisesInfo(token, codes, productGroup, cancellationToken),
                    cancellationToken);

                if (info.IsFailure)
                {
                    errors.Add(info.Error);
                    continue;
                }

                var facts = new List<GisMtCisInfo>();
                var parsed = true;

                foreach (var body in info.Value)
                {
                    var page = GisMtCisInfoParser.ParseCisInfo(body);
                    if (page.IsFailure)
                    {
                        errors.Add(page.Error);
                        parsed = false;
                        break;
                    }

                    facts.AddRange(page.Value);
                }

                if (!parsed)
                    continue;

                var byCode = new Dictionary<string, GisMtCisInfo>(StringComparer.Ordinal);
                foreach (var fact in facts)
                {
                    Remember(byCode, fact.Cis, fact);
                    Remember(byCode, fact.RequestedCis, fact);
                    Remember(byCode, fact.Sgtin, fact);
                }

                var refreshes = new List<GisMtSoldRefresh>();

                foreach (var mark in batch)
                {
                    var code = Code(mark);
                    if (code.Length == 0 || !byCode.TryGetValue(code, out var fact))
                        continue;

                    if (string.IsNullOrWhiteSpace(fact.Status))
                        continue;

                    var introduced = !fact.MarkWithdraw
                        && string.Equals(
                            fact.Status.Trim(),
                            IntroducedStatus,
                            StringComparison.OrdinalIgnoreCase);

                    refreshes.Add(new GisMtSoldRefresh
                    {
                        Id = mark.Id,
                        Status = fact.Status.Trim(),
                        ExpireDate = fact.ExpireDate ?? mark.ExpireDate,
                        InfoLoadedAt = loadedAt,
                        ClearSold = introduced
                    });
                }

                if (refreshes.Count == 0)
                    continue;

                var saved = await _marks.RefreshSold(refreshes);
                if (saved.IsFailure)
                {
                    errors.Add(saved.Error);
                    continue;
                }

                cleared += saved.Value;
            }
        }

        report.MarksSoldCleared = cleared;
        progress?.Invoke($"списанных в обороте {report.MarksSoldChecked}, пометка снята {cleared}");
    }

    private static string Code(GisMtMarkEntity mark) =>
        !string.IsNullOrWhiteSpace(mark.Cis) ? mark.Cis.Trim() : (mark.Id ?? string.Empty).Trim();

    private static void Remember(Dictionary<string, GisMtCisInfo> byCode, string code, GisMtCisInfo fact)
    {
        if (!string.IsNullOrWhiteSpace(code))
            byCode[code.Trim()] = fact;
    }

    private async Task FillCatalog(
        OrganizationEntity organization,
        HashSet<string> gtins,
        List<string> errors,
        CancellationToken cancellationToken)
    {
        if (gtins.Count == 0)
            return;

        var known = await _catalog.Existing(gtins);
        if (known.IsFailure)
        {
            errors.Add(known.Error);
            return;
        }

        var missing = gtins.Where(gtin => !known.Value.Contains(gtin)).ToList();

        if (missing.Count == 0)
            return;

        var token = _applicationState.TrueApiToken(organization.Inn).Token;
        var body = await Tracked(
            organization,
            "product/info",
            $"gtins={missing.Count}",
            () => _client.ProductInfo(token, missing, cancellationToken),
            cancellationToken);

        if (body.IsFailure)
        {
            errors.Add($"product/info: {body.Error}");
            return;
        }

        var products = ParseProducts(body.Value);
        if (products.IsFailure)
        {
            errors.Add($"product/info: {products.Error}");
            return;
        }

        var rows = GtinCatalog.Missing(known.Value, products.Value);
        if (rows.Count == 0)
            return;

        if (!await _catalog.AddRange(rows))
            errors.Add("product/info: ошибка сохранения каталога GTIN");
    }

    private async Task<Result<T>> Tracked<T>(
        OrganizationEntity organization,
        string method,
        string parameters,
        Func<Task<Result<T>>> call,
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
            responseBody: result.IsSuccess ? Describe(result.Value) : GisMtHttpError.Body(result.Error),
            DateTimeOffset.UtcNow);

        var saved = await _requests.Add(entry);
        if (saved.IsFailure)
            _logger.LogWarning("Журнал ГИС МТ: {Error}", saved.Error);

        // В отчёт, фоновую задачу и описание статуса идёт короткий текст: тело ответа остаётся в журнале.
        return result.IsFailure
            ? Result.Failure<T>(GisMtHttpError.Text(result.Error))
            : result;
    }

    private static string Describe<T>(T value) => value switch
    {
        string text => text,
        IEnumerable<string> parts => string.Join(string.Empty, parts),
        _ => string.Empty
    };

    private static List<string> ProductGroups(OrganizationEntity organization) =>
        (organization.GisMtProductGroups ?? [])
            .Select(group => group.Name ?? string.Empty)
            .Select(name => name.Trim())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Названия новых GTIN. Не-JSON — отказ: иначе сутки остатков закроются, а названия не запишутся.
    /// </summary>
    private static Result<List<GtinCatalogEntity>> ParseProducts(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return Result.Failure<List<GtinCatalogEntity>>("product/info вернул пустое тело");

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return Result.Failure<List<GtinCatalogEntity>>("product/info вернул не объект");

            if (!document.RootElement.TryGetProperty("results", out var items) || items.ValueKind != JsonValueKind.Array)
                return Result.Failure<List<GtinCatalogEntity>>("product/info вернул объект без массива results");

            var result = new List<GtinCatalogEntity>();

            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                var gtin = Text(item, "gtin");
                if (gtin.Length == 0)
                    continue;

                result.Add(new GtinCatalogEntity
                {
                    Id = gtin,
                    Gtin = gtin,
                    Name = Text(item, "name"),
                    ProductGroup = Text(item, "productGroup"),
                    ProductGroupId = Int(item, "productGroupId")
                });
            }

            return Result.Success(result);
        }
        catch (JsonException)
        {
            return Result.Failure<List<GtinCatalogEntity>>("product/info вернул не JSON");
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() ?? string.Empty
            : string.Empty;

    private static int Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var number)
            ? number
            : 0;
}
