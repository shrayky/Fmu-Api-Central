using System.Text.Json;
using CSharpFunctionalExtensions;
using Domain.AppState.Interfaces;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Domain.GisMt.Interfaces;
using Domain.GisMt.Models;
using Domain.TrueApiIntegration;

namespace Application.Tests;

/// <summary>
/// Клиент True API для тестов: отдаёт заготовленные тела, считает вызовы и делит коды на пачки по 1000.
/// </summary>
public sealed class StubGisMtTrueApiClient : IGisMtTrueApiClient
{
    public string DocumentListJson { get; set; } = """{"results":[],"nextPage":false}""";

    public Dictionary<string, List<string>> CisesByDocument { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, string> Documents { get; } = new(StringComparer.Ordinal);

    public string CisesSearchJson { get; set; } = """{"isLastPage":true,"result":[]}""";

    /// <summary>Страницы cises/search по порядку; когда кончатся, отдаётся CisesSearchJson.</summary>
    public List<string> CisesSearchPages { get; } = [];

    /// <summary>Сведения о коде для cises/info: код → (gtin, printView).</summary>
    public Dictionary<string, (string Gtin, string PrintView)> CisInfoByCode { get; } = new(StringComparer.Ordinal);

    /// <summary>Статус кода в cises/info: код → status. Кода нет — INTRODUCED.</summary>
    public Dictionary<string, string> CisStatusByCode { get; } = new(StringComparer.Ordinal);

    /// <summary>Коды с выбытием от невладельца: markWithdraw = true в cises/info.</summary>
    public HashSet<string> MarkWithdrawCodes { get; } = new(StringComparer.Ordinal);

    /// <summary>Тип упаковки для cises/info: код → packageType. Кода нет — штучная марка.</summary>
    public Dictionary<string, string> PackageTypesByCode { get; } = new(StringComparer.Ordinal);

    /// <summary>Вложения упаковок для cises/aggregated/list: код упаковки → коды вложений.</summary>
    public Dictionary<string, List<string>> Aggregation { get; } = new(StringComparer.Ordinal);

    /// <summary>Отказ cises/aggregated/list: подбор без вложений проверяется без сети.</summary>
    public string? AggregationError { get; set; }

    public List<int> AggregatedListBatches { get; } = [];

    public Dictionary<string, string> Products { get; } = new(StringComparer.Ordinal);

    public Result<string> CreateReceiptResult { get; set; } = Result.Success("doc-1");

    public int ParticipantsCalls { get; private set; }

    public List<string> DocumentListCalls { get; } = [];

    public Dictionary<string, string> DocumentListErrors { get; } = new(StringComparer.Ordinal);

    public List<string> DocumentInfoCalls { get; } = [];

    /// <summary>Отказ doc/info по номеру документа: проверка статуса без сети.</summary>
    public Dictionary<string, string> DocumentInfoErrors { get; } = new(StringComparer.Ordinal);

    public List<int> CisesInfoBatches { get; } = [];

    /// <summary>Подмена тела cises/info: кривой ответ проверяется без сети.</summary>
    public string? CisesInfoBody { get; set; }

    /// <summary>Коды, которых нет в ответе cises/info: дочитка не должна менять такую строку.</summary>
    public HashSet<string> CisesInfoOmit { get; } = new(StringComparer.Ordinal);

    public List<string> CisesSearchCalls { get; } = [];

    public List<List<string>> ProductInfoCalls { get; } = [];

    /// <summary>Подмена тела product/info: кривой ответ проверяется без сети.</summary>
    public string? ProductInfoBody { get; set; }

    /// <summary>Отказ cises/search строкой: тело ответа в журнале проверяется без сети.</summary>
    public string? CisesSearchError { get; set; }

    public List<string> CreateReceiptCalls { get; } = [];

    /// <summary>Вызывается внутри CreateReceipt: отмена и отказ клиента проверяются без сети.</summary>
    public Action? OnCreateReceipt { get; set; }

    public Task<Result<GisMtParticipants>> Participants(
        string token,
        string inn,
        CancellationToken cancellationToken = default)
    {
        ParticipantsCalls++;
        return Task.FromResult(Result.Success(new GisMtParticipants()));
    }

    public Task<Result<string>> DocumentList(
        string token,
        string productGroup,
        string receiverInn,
        DateTime dateFrom,
        DateTime dateTo,
        IReadOnlyCollection<string> documentTypes,
        string? did = null,
        string? orderedColumnValue = null,
        CancellationToken cancellationToken = default)
    {
        DocumentListCalls.Add(productGroup);
        if (DocumentListErrors.TryGetValue(productGroup, out var error))
            return Task.FromResult(Result.Failure<string>(error));

        return Task.FromResult(Result.Success(DocumentListJson));
    }

    public Task<Result<string>> DocumentInfo(
        string token,
        string documentId,
        string productGroup,
        CancellationToken cancellationToken = default)
    {
        DocumentInfoCalls.Add(documentId);

        if (DocumentInfoErrors.TryGetValue(documentId, out var error))
            return Task.FromResult(Result.Failure<string>(error));

        if (Documents.TryGetValue(documentId, out var body))
            return Task.FromResult(Result.Success(body));

        var cises = CisesByDocument.TryGetValue(documentId, out var list) ? list : [];
        var json = JsonSerializer.Serialize(new { number = documentId, cisesList = cises });

        return Task.FromResult(Result.Success(json));
    }

    public Task<Result<List<string>>> CisesInfo(
        string token,
        IReadOnlyCollection<string> cises,
        string? productGroup = null,
        CancellationToken cancellationToken = default)
    {
        var bodies = new List<string>();

        if (CisesInfoBody is not null)
        {
            CisesInfoBatches.Add(cises.Count);
            return Task.FromResult(Result.Success(new List<string> { CisesInfoBody }));
        }

        foreach (var batch in cises.Chunk(1000))
        {
            CisesInfoBatches.Add(batch.Length);
            var present = batch.Where(cis => !CisesInfoOmit.Contains(cis)).ToArray();
            if (present.Length == 0)
            {
                bodies.Add("""[{"cisInfo":{"cis":"other","status":"INTRODUCED"}}]""");
                continue;
            }

            var items = present.Select(cis =>
            {
                var known = CisInfoByCode.TryGetValue(cis, out var info) ? info : default;
                var gtin = string.IsNullOrEmpty(known.Gtin) ? "04610000000001" : known.Gtin;
                var printView = string.IsNullOrEmpty(known.PrintView) ? cis : known.PrintView;
                var packageType = PackageTypesByCode.TryGetValue(cis, out var type) ? type : "UNIT";
                var status = CisStatusByCode.TryGetValue(cis, out var state) ? state : "INTRODUCED";

                return JsonSerializer.Serialize(new
                {
                    cisInfo = new
                    {
                        cis,
                        gtin,
                        printView,
                        packageType,
                        status,
                        markWithdraw = MarkWithdrawCodes.Contains(cis),
                        productGroup = productGroup ?? "milk",
                        productGroupId = 8
                    }
                });
            });

            bodies.Add($"[{string.Join(",", items)}]");
        }

        return Task.FromResult(Result.Success(bodies));
    }

    public Task<Result<List<string>>> AggregatedList(
        string token,
        IReadOnlyCollection<string> cises,
        string? productGroup = null,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(AggregationError))
            return Task.FromResult(Result.Failure<List<string>>(AggregationError));

        var bodies = new List<string>();

        foreach (var batch in cises.Chunk(1000))
        {
            AggregatedListBatches.Add(batch.Length);

            var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var cis in batch)
            {
                if (Aggregation.TryGetValue(cis, out var children))
                    map[cis] = children;
            }

            bodies.Add(JsonSerializer.Serialize(map));
        }

        return Task.FromResult(Result.Success(bodies));
    }

    public Task<Result<string>> CisesSearch(
        string token,
        string productGroup,
        string status,
        int perPage = 1000,
        string? lastEmissionDate = null,
        string? sgtin = null,
        CancellationToken cancellationToken = default)
    {
        CisesSearchCalls.Add($"{productGroup}:{status}");

        if (!string.IsNullOrEmpty(CisesSearchError))
            return Task.FromResult(Result.Failure<string>(CisesSearchError));

        if (CisesSearchPages.Count > 0)
        {
            var page = CisesSearchPages[0];
            CisesSearchPages.RemoveAt(0);
            return Task.FromResult(Result.Success(page));
        }

        return Task.FromResult(Result.Success(CisesSearchJson));
    }

    public Task<Result<string>> ProductInfo(
        string token,
        IReadOnlyCollection<string> gtins,
        CancellationToken cancellationToken = default)
    {
        ProductInfoCalls.Add(gtins.ToList());

        if (ProductInfoBody is not null)
            return Task.FromResult(Result.Success(ProductInfoBody));

        // Формат True API: products приходят в results, название — в name.
        var items = gtins.Select(gtin => new
        {
            gtin,
            name = $"Товар {gtin}",
            productGroup = "milk",
            productGroupId = 8
        });

        return Task.FromResult(Result.Success(JsonSerializer.Serialize(new { results = items })));
    }

    public Task<Result<string>> CreateReceipt(
        string token,
        string productGroup,
        string productDocument,
        string signature,
        CancellationToken cancellationToken = default)
    {
        CreateReceiptCalls.Add(productDocument);
        OnCreateReceipt?.Invoke();
        return Task.FromResult(CreateReceiptResult);
    }
}

/// <summary>
/// Репозиторий документов ГИС МТ для тестов: помнит сохранённые номера.
/// </summary>
public sealed class StubGisMtDocumentRepository : IGisMtDocumentRepository
{
    public HashSet<string> Existing { get; } = new(StringComparer.Ordinal);

    public List<GisMtDocumentEntity> Saved { get; } = [];

    public string? GetError { get; set; }

    public Task<Result<GisMtDocumentEntity?>> Get(string id)
    {
        if (!string.IsNullOrEmpty(GetError))
            return Task.FromResult(Result.Failure<GisMtDocumentEntity?>(GetError));

        return Task.FromResult(Result.Success(Saved.FirstOrDefault(document => document.Id == id)));
    }

    public Task<bool> Exists(string id) => Task.FromResult(Existing.Contains(id));

    public Task<bool> Save(GisMtDocumentEntity entity)
    {
        Saved.Add(entity);
        Existing.Add(entity.Id);
        return Task.FromResult(true);
    }

    public Task<Result<List<GisMtDocumentEntity>>> Search(
        string organisationInn,
        string status,
        DateTime? before,
        int pageSize) => Task.FromResult(Result.Success(Saved
            .Where(document => string.IsNullOrEmpty(organisationInn) || document.OrganisationInn == organisationInn)
            .Where(document => string.IsNullOrEmpty(status) || document.Status == status)
            .Where(document => before == null || document.LoadedAt <= before)
            .Take(pageSize)
            .ToList()));
}

/// <summary>
/// Репозиторий марок для тестов: хранит марки в памяти и считает сохранения.
/// </summary>
public sealed class StubGisMtMarkRepository : IGisMtMarkRepository
{
    public Dictionary<string, GisMtMarkEntity> Store { get; } = new(StringComparer.Ordinal);

    public List<List<GisMtMarkEntity>> SaveRangeCalls { get; } = [];

    public List<(string SGtin, bool Sold)> StateChanges { get; } = [];

    public Action<string, bool>? OnStateChange { get; set; }

    public string? RejectSoldSgtin { get; set; }

    /// <summary>Отказ снятия пометки «списана»: возврат марок после отказа ГИС МТ.</summary>
    public string? RejectReleaseSgtin { get; set; }

    public List<GisMtMarkEntity> CleanupCandidates { get; } = [];

    public List<GisMtMarkEntity> ExpiredMarks { get; } = [];

    public int ExpiredUnsoldCalls { get; private set; }

    public string? ExpiredUnsoldError { get; set; }

    public Task<Result<List<GisMtMarkEntity>>> ExpiredReport(
        string organisationInn,
        string productGroup,
        DateTime utcNow) =>
        Task.FromResult(Result.Success(new List<GisMtMarkEntity>()));

    public Task<Result<List<GisMtExpiredTotal>>> ExpiredTotals(
        string organisationInn,
        string productGroup,
        DateTime utcNow) =>
        Task.FromResult(Result.Success(new List<GisMtExpiredTotal>()));

    public Task<Result<GisMtExpiredSlice>> ExpiredReportPage(
        string organisationInn,
        string productGroup,
        int skip,
        int limit,
        DateTime utcNow) =>
        Task.FromResult(Result.Success(new GisMtExpiredSlice()));

    public Task<Result<List<GisMtMarkEntity>>> ExpiredReportGroup(
        string organisationInn,
        string productGroup,
        DateTime utcNow) =>
        Task.FromResult(Result.Success(new List<GisMtMarkEntity>()));

    public Task<Result<List<GisMtMarkEntity>>> ExpiredUnsold(
        string organisationInn,
        DateTime utcNow,
        int limit,
        DateTime? afterExpire = null,
        string? afterId = null)
    {
        ExpiredUnsoldCalls++;

        if (!string.IsNullOrEmpty(ExpiredUnsoldError))
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>(ExpiredUnsoldError));

        var rows = ExpiredMarks
            .Where(mark => mark.OrganisationInn == organisationInn)
            .Where(mark => afterExpire == null
                || mark.ExpireDate > afterExpire
                || (mark.ExpireDate == afterExpire && string.Compare(mark.Id, afterId, StringComparison.Ordinal) > 0))
            .OrderBy(mark => mark.ExpireDate)
            .ThenBy(mark => mark.Id, StringComparer.Ordinal)
            .Take(limit)
            .ToList();

        return Task.FromResult(Result.Success(rows));
    }

    public Task<Result<GisMtMarkEntity?>> Get(string id) =>
        Task.FromResult(Result.Success<GisMtMarkEntity?>(Store.TryGetValue(id, out var mark) ? mark : null));

    public Task<Result<Dictionary<string, DateTime>>> Expiries(IEnumerable<string> cises)
    {
        var codes = cises.ToHashSet(StringComparer.Ordinal);

        return Task.FromResult(Result.Success(Store.Values
            .Where(mark => mark.ExpireDate.HasValue && codes.Contains(mark.Cis))
            .GroupBy(mark => mark.Cis, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().ExpireDate!.Value, StringComparer.Ordinal)));
    }

    public Task<Result<HashSet<string>>> AvailableCises(IEnumerable<string> cises)
    {
        var codes = cises.ToHashSet(StringComparer.Ordinal);

        return Task.FromResult(Result.Success(Store.Values
            .Concat(ExpiredMarks)
            .Where(mark => !mark.Sold
                && string.Equals(mark.Status, "INTRODUCED", StringComparison.OrdinalIgnoreCase)
                && codes.Contains(mark.Cis))
            .Select(mark => mark.Cis)
            .ToHashSet(StringComparer.Ordinal)));
    }

    public async Task<bool> Save(GisMtMarkEntity entity)
    {
        Store[entity.Id] = entity;
        return await Task.FromResult(true);
    }

    public bool SaveRangeOk { get; set; } = true;

    public Task<bool> SaveRange(IEnumerable<GisMtMarkEntity> entities)
    {
        if (!SaveRangeOk)
            return Task.FromResult(false);

        var list = entities.ToList();
        SaveRangeCalls.Add(list);

        foreach (var entity in list)
            Store[entity.Id] = entity;

        return Task.FromResult(true);
    }

    public Task<Result<GisMtMarkEntity>> ChangeState(string sGtin, bool sold)
    {
        OnStateChange?.Invoke(sGtin, sold);

        if (sold && sGtin == RejectSoldSgtin)
            return Task.FromResult(Result.Failure<GisMtMarkEntity>($"Марка {sGtin} не обновлена"));

        if (!sold && sGtin == RejectReleaseSgtin)
            return Task.FromResult(Result.Failure<GisMtMarkEntity>($"Марка {sGtin} не обновлена"));

        StateChanges.Add((sGtin, sold));

        if (!Store.TryGetValue(sGtin, out var mark))
            return Task.FromResult(Result.Failure<GisMtMarkEntity>($"Марка {sGtin} не найдена"));

        mark.Sold = sold;
        return Task.FromResult(Result.Success(mark));
    }

    public List<GisMtMarkEntity> SoldIntroducedMarks { get; } = [];

    public string? SoldIntroducedError { get; set; }

    public List<GisMtSoldRefresh> SoldRefreshes { get; } = [];

    public string? RefreshSoldError { get; set; }

    public Task<Result<List<GisMtMarkEntity>>> SoldIntroduced(string organisationInn)
    {
        if (!string.IsNullOrEmpty(SoldIntroducedError))
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>(SoldIntroducedError));

        var rows = SoldIntroducedMarks
            .Where(mark => string.IsNullOrEmpty(mark.OrganisationInn) || mark.OrganisationInn == organisationInn)
            .ToList();

        return Task.FromResult(Result.Success(rows));
    }

    public Task<Result<int>> RefreshSold(IEnumerable<GisMtSoldRefresh> rows)
    {
        if (!string.IsNullOrEmpty(RefreshSoldError))
            return Task.FromResult(Result.Failure<int>(RefreshSoldError));

        var cleared = 0;

        foreach (var row in rows)
        {
            SoldRefreshes.Add(row);

            if (Store.TryGetValue(row.Id, out var mark))
            {
                mark.Status = row.Status;
                if (row.ExpireDate.HasValue)
                    mark.ExpireDate = row.ExpireDate;
                mark.InfoLoadedAt = row.InfoLoadedAt;
            }

            if (row.ClearSold)
                cleared++;
        }

        return Task.FromResult(Result.Success(cleared));
    }

    public List<GisMtMarkEntity> UnsoldIntroducedMarks { get; } = [];

    public string? UnsoldIntroducedError { get; set; }

    public List<GisMtSoldRefresh> StatusRefreshes { get; } = [];

    public string? RefreshStatusError { get; set; }

    public Task<Result<List<GisMtMarkEntity>>> UnsoldIntroduced(string organisationInn, string productGroup)
    {
        if (!string.IsNullOrEmpty(UnsoldIntroducedError))
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>(UnsoldIntroducedError));

        var rows = UnsoldIntroducedMarks
            .Where(mark => string.IsNullOrEmpty(mark.OrganisationInn) || mark.OrganisationInn == organisationInn)
            .Where(mark => string.IsNullOrEmpty(productGroup)
                || string.Equals(mark.ProductGroup, productGroup, StringComparison.OrdinalIgnoreCase))
            .Where(mark => !mark.Sold)
            .ToList();

        return Task.FromResult(Result.Success(rows));
    }

    public Task<Result<int>> RefreshStatus(IEnumerable<GisMtSoldRefresh> rows)
    {
        if (!string.IsNullOrEmpty(RefreshStatusError))
            return Task.FromResult(Result.Failure<int>(RefreshStatusError));

        var changed = 0;

        foreach (var row in rows)
        {
            StatusRefreshes.Add(row);

            if (Store.TryGetValue(row.Id, out var mark) && !mark.Sold)
            {
                mark.Status = row.Status ?? string.Empty;
                if (row.ExpireDate.HasValue)
                    mark.ExpireDate = row.ExpireDate;
                mark.InfoLoadedAt = row.InfoLoadedAt;
            }

            if (!string.Equals(row.Status?.Trim(), "INTRODUCED", StringComparison.OrdinalIgnoreCase))
                changed++;
        }

        return Task.FromResult(Result.Success(changed));
    }

    public string? CleanupInn { get; private set; }

    public int CleanupReads { get; private set; }

    public Action? OnCleanupRead { get; set; }

    public string? CleanupError { get; set; }

    public bool DeleteFails { get; set; }

    public int DeleteCalls { get; private set; }

    public Task<Result<List<GisMtMarkEntity>>> GetForCleanup(string organisationInn, DateTime olderThanUtc, int limit)
    {
        CleanupInn = organisationInn;
        CleanupReads++;
        OnCleanupRead?.Invoke();
        if (!string.IsNullOrEmpty(CleanupError))
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>(CleanupError));

        if (CleanupReads > 2)
            return Task.FromResult(Result.Success(new List<GisMtMarkEntity>()));

        return Task.FromResult(Result.Success(CleanupCandidates.Take(limit).ToList()));
    }

    public Task<bool> Delete(string id)
    {
        DeleteCalls++;
        if (DeleteFails)
            return Task.FromResult(false);

        Store.Remove(id);
        return Task.FromResult(true);
    }

    public Task<Result<GisMtMarkSearchResult>> Search(
        string searchTerm,
        int page,
        int pageSize,
        string? productGroup = null) => throw new NotImplementedException();

    public async Task<Result<GisMtRowsPage<GisMtMarkEntity>>> List(
        string organisationInn,
        string productGroup,
        string search,
        string? bookmark,
        int limit,
        string? expired,
        string? introduced,
        DateTime utcNow,
        IReadOnlyCollection<string>? organisationInns = null)
    {
        var code = (search ?? "").Trim();
        var inns = organisationInns?
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .ToHashSet(StringComparer.Ordinal);
        var matched = Store.Values
            .Where(mark => inns is { Count: > 0 }
                ? inns.Contains(mark.OrganisationInn)
                : string.IsNullOrEmpty(organisationInn) || mark.OrganisationInn == organisationInn)
            .Where(mark => string.IsNullOrEmpty(productGroup) || mark.ProductGroup == productGroup)
            .Where(mark => code.Length == 0
                || string.Equals(mark.SGtin, code, StringComparison.Ordinal)
                || string.Equals(mark.Cis, code, StringComparison.Ordinal))
            .ToList();

        var page = await GisMtMarkPage.Collect(
            bookmark,
            limit,
            (cursor, batchSize) =>
            {
                var start = int.TryParse(cursor, out var index) ? index : 0;
                IReadOnlyList<GisMtMarkEntity> docs = matched.Skip(start).Take(batchSize).ToList();
                return Task.FromResult((docs, (start + docs.Count).ToString()));
            },
            mark => GisMtMarkFilter.Shown(mark, expired, introduced, utcNow));

        return Result.Success(page);
    }
}

/// <summary>
/// Журнал вызовов True API для тестов: собирает записи без CouchDB.
/// </summary>
public sealed class StubGisMtRequestRepository : IGisMtRequestRepository
{
    public List<GisMtRequestEntity> Records { get; } = [];

    public Task<Result> Add(GisMtRequestEntity request)
    {
        Records.Add(request);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<GisMtRowsPage<GisMtRequestEntity>>> Page(GisMtRequestQuery query)
    {
        var rows = Records
            .Skip(Math.Max(0, query.Skip))
            .Take(Math.Max(1, query.Limit))
            .ToList();

        return Task.FromResult(Result.Success(new GisMtRowsPage<GisMtRequestEntity>
        {
            Rows = rows,
            Skip = query.Skip,
            HasMore = Records.Count > query.Skip + rows.Count
        }));
    }

    public Task<Result<GisMtRequestEntity?>> Get(string id) =>
        Task.FromResult(Result.Success(Records.FirstOrDefault(record => record.Id == id)));

    public Task<Result> DeleteExpired(DateTimeOffset now, TimeSpan successRetention, TimeSpan failureRetention)
    {
        Records.RemoveAll(request =>
            GisMtRequestRetention.Expired(request, now, successRetention, failureRetention));
        return Task.FromResult(Result.Success());
    }
}

/// <summary>
/// Каталог GTIN для тестов: помнит известные коды и добавленные строки.
/// </summary>
public sealed class StubGtinCatalogRepository(params string[] known) : IGtinCatalogRepository
{
    public HashSet<string> Known { get; } = new(known, StringComparer.Ordinal);

    public List<GtinCatalogEntity> Added { get; } = [];

    /// <summary>Отказ чтения каталога: подставка ведёт себя как сломанный файл SQLite.</summary>
    public string? ReadError { get; set; }

    public Task<Result<List<string>>> Existing(IEnumerable<string> gtins) =>
        Answered(() => gtins.Where(gtin => Known.Contains(gtin)).ToList());

    public Task<bool> AddRange(IEnumerable<GtinCatalogEntity> entities)
    {
        foreach (var entity in entities)
        {
            Added.Add(entity);
            Known.Add(entity.Gtin);
        }

        return Task.FromResult(true);
    }

    public Task<Result<List<GtinCatalogEntity>>> Find(IEnumerable<string> gtins) =>
        Answered(() => Added.Where(row => gtins.Contains(row.Gtin)).ToList());

    private Task<Result<List<T>>> Answered<T>(Func<List<T>> read) =>
        Task.FromResult(string.IsNullOrEmpty(ReadError)
            ? Result.Success(read())
            : Result.Failure<List<T>>(ReadError));

    public Task<Result<GisMtRowsPage<GtinCatalogEntity>>> Search(
        string gtin,
        string productGroup,
        int skip,
        int limit)
    {
        var rows = Added
            .Where(row => string.IsNullOrEmpty(gtin) || row.Gtin.Contains(gtin, StringComparison.Ordinal))
            .Where(row => string.IsNullOrEmpty(productGroup) || row.ProductGroup == productGroup)
            .Skip(Math.Max(0, skip))
            .Take(Math.Max(1, limit))
            .ToList();

        return Task.FromResult(Result.Success(new GisMtRowsPage<GtinCatalogEntity>
        {
            Rows = rows,
            Skip = skip,
            HasMore = Added.Count > skip + rows.Count
        }));
    }
}

/// <summary>
/// Репозиторий актов списания для тестов: хранит акты в памяти и помнит занятые коды.
/// </summary>
public sealed class StubGisMtReceiptRepository : IGisMtReceiptRepository
{
    public List<string> ReservedCises { get; } = [];

    public string? ActiveCisesError { get; set; }

    public string? SendingError { get; set; }

    public List<GisMtReceiptEntity> Saved { get; } = [];

    public string? RejectStatus { get; set; }

    public Task<bool> Save(GisMtReceiptEntity receipt)
    {
        if (!string.IsNullOrEmpty(RejectStatus) && receipt.Status == RejectStatus)
            return Task.FromResult(false);

        Saved.RemoveAll(saved => saved.Id == receipt.Id);
        Saved.Add(new GisMtReceiptEntity
        {
            Id = receipt.Id,
            OrganisationInn = receipt.OrganisationInn,
            ProductGroup = receipt.ProductGroup,
            ProductGroupId = receipt.ProductGroupId,
            Kind = receipt.Kind,
            Reason = receipt.Reason,
            Status = receipt.Status,
            Lines = receipt.Lines.ToList(),
            GisMtDocumentId = receipt.GisMtDocumentId,
            GisMtStatus = receipt.GisMtStatus,
            GisMtStatusText = receipt.GisMtStatusText,
            GisMtStatusCheckedAt = receipt.GisMtStatusCheckedAt,
            GisMtMarksReleased = receipt.GisMtMarksReleased,
            Error = receipt.Error,
            CreatedAt = receipt.CreatedAt,
            UpdatedAt = receipt.UpdatedAt
        });
        return Task.FromResult(true);
    }

    public Task<Result<GisMtReceiptEntity?>> Get(string id) =>
        Task.FromResult(Result.Success(Saved.FirstOrDefault(receipt => receipt.Id == id)));

    public Action? OnDrafts { get; set; }

    public Task<Result<List<GisMtReceiptEntity>>> Drafts(string organisationInn)
    {
        OnDrafts?.Invoke();
        return Task.FromResult(Result.Success(ByStatus(organisationInn, GisMtReceiptStatus.Draft)));
    }

    public Task<Result<List<GisMtReceiptEntity>>> Sending(string organisationInn)
    {
        if (!string.IsNullOrEmpty(SendingError))
            return Task.FromResult(Result.Failure<List<GisMtReceiptEntity>>(SendingError));

        return Task.FromResult(Result.Success(ByStatus(organisationInn, GisMtReceiptStatus.Sending)));
    }

    public Task<Result<GisMtReceiptPendingPage>> PendingStatuses(
        string organisationInn,
        DateTime createdAfter,
        string? bookmark,
        int limit)
    {
        var offset = int.TryParse(bookmark, out var parsed) ? Math.Max(0, parsed) : 0;
        var rows = Saved
            .Where(receipt => receipt.OrganisationInn == organisationInn
                && receipt.Status == GisMtReceiptStatus.Sent
                && receipt.CreatedAt >= createdAfter)
            .OrderByDescending(receipt => receipt.CreatedAt)
            .ThenBy(receipt => receipt.Id, StringComparer.Ordinal)
            .Skip(offset)
            .Take(limit)
            .ToList();

        return Task.FromResult(Result.Success(new GisMtReceiptPendingPage
        {
            Rows = rows,
            Bookmark = rows.Count == limit ? (offset + rows.Count).ToString() : string.Empty
        }));
    }

    public Task<Result<List<GisMtReceiptEntity>>> SearchAwaitingGisMt(
        string organisationInn,
        DateTime? before,
        int pageSize) => Task.FromResult(Result.Success(Saved
            .Where(receipt => receipt.OrganisationInn == organisationInn)
            .Where(receipt => before == null || receipt.CreatedAt <= before)
            .Where(GisMtReceiptRules.AwaitsGisMtStatus)
            .OrderByDescending(receipt => receipt.CreatedAt)
            .ThenBy(receipt => receipt.Id, StringComparer.Ordinal)
            .Take(pageSize)
            .ToList()));

    private List<GisMtReceiptEntity> ByStatus(string organisationInn, string status) =>
        Saved
            .Where(receipt => receipt.OrganisationInn == organisationInn && receipt.Status == status)
            .ToList();

    public Task<Result<List<string>>> ActiveCises(string organisationInn)
    {
        if (!string.IsNullOrEmpty(ActiveCisesError))
            return Task.FromResult(Result.Failure<List<string>>(ActiveCisesError));

        return Task.FromResult(Result.Success(ReservedCises.ToList()));
    }

    public Task<Result<List<GisMtReceiptEntity>>> Search(
        string organisationInn,
        string status,
        DateTime? before,
        int pageSize) => Task.FromResult(Result.Success(Saved
            .Where(receipt => string.IsNullOrEmpty(status) || receipt.Status == status)
            .Where(receipt => before == null || receipt.CreatedAt < before)
            .Take(pageSize)
            .ToList()));
}

/// <summary>
/// Подпись акта для тестов: возвращает фиксированную строку.
/// </summary>
public sealed class StubGisMtReceiptSigner : IGisMtReceiptSigner
{
    public List<string> Bodies { get; } = [];

    public Result<string>? SignResult { get; set; }

    public Task<Result<string>> Sign(
        string certificate,
        string password,
        string body,
        CancellationToken cancellationToken = default)
    {
        Bodies.Add(body);
        return Task.FromResult(SignResult ?? Result.Success("sign"));
    }
}

/// <summary>
/// Состояние приложения для тестов ГИС МТ: отдаёт токен True API по ИНН.
/// </summary>
public sealed class StubApplicationState : IApplicationState
{
    public Dictionary<string, string> Tokens { get; } = new(StringComparer.Ordinal);

    public void DbStateUpdate(bool isOnline) { }
    public bool DbState() => true;
    public void UpdateNeedRestart(bool need) { }
    public bool NeedRestart() => false;
    public void UpdateTrueApiToken(string inn, string token, DateTime lifeUntil) { }
    public TrueApiToken TrueApiToken(string inn) =>
        Tokens.TryGetValue(inn, out var token) ? new TrueApiToken { Token = token } : new();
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
