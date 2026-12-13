using System.Text.Json;
using CouchDb.Dto;
using CSharpFunctionalExtensions;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CouchDb.Repositories;

/// <summary>
/// Репозиторий актов списания просроченных марок.
/// </summary>
public class GisMtReceiptRepository : BaseCouchDbRepository<GisMtReceiptEntity>, IGisMtReceiptRepository
{
    public GisMtReceiptRepository(IServiceProvider services) : base(
        services.GetRequiredService<Context>().GisMtReceipts, services)
    {
    }

    public async Task<bool> Save(GisMtReceiptEntity receipt)
    {
        if (!_appState.DbState())
            return false;

        if (string.IsNullOrEmpty(receipt.Id))
            receipt.Id = Guid.NewGuid().ToString("N");

        var existing = await GetByIdAsync(receipt.Id);
        if (existing == null)
            return await CreateAsync(receipt);

        return await UpdateAsync(receipt.Id, receipt);
    }

    public async Task<Result<GisMtReceiptEntity?>> Get(string id)
    {
        if (!_appState.DbState())
            return Result.Failure<GisMtReceiptEntity?>(DatabaseUnavailable);

        return Result.Success(await GetByIdAsync(id));
    }

    public Task<Result<List<string>>> ActiveCises(string organisationInn)
    {
        if (!_appState.DbState())
            return Task.FromResult(Result.Failure<List<string>>(DatabaseUnavailable));

        return GisMtReceiptQuery.ReadCises((status, bookmark, limit) =>
            Find(GisMtReceiptQuery.Active(organisationInn, status, bookmark, limit)));
    }

    public Task<Result<List<GisMtReceiptEntity>>> Search(
        string organisationInn,
        string status,
        DateTime? before,
        int pageSize)
    {
        if (!_appState.DbState())
            return Task.FromResult(Result.Failure<List<GisMtReceiptEntity>>(DatabaseUnavailable));

        return MangoWindow.Read(
            before,
            pageSize,
            limit => ExecuteMangoQueryAsync(GisMtReceiptQuery.Search(organisationInn, status, before, limit)),
            receipt => receipt.CreatedAt);
    }

    public Task<Result<List<GisMtReceiptEntity>>> Drafts(string organisationInn) =>
        ByStatus(organisationInn, GisMtReceiptStatus.Draft);

    public Task<Result<List<GisMtReceiptEntity>>> Sending(string organisationInn) =>
        ByStatus(organisationInn, GisMtReceiptStatus.Sending);

    public async Task<Result<GisMtReceiptPendingPage>> PendingStatuses(
        string organisationInn,
        DateTime createdAfter,
        string? bookmark,
        int limit)
    {
        if (!_appState.DbState())
            return Result.Failure<GisMtReceiptPendingPage>(DatabaseUnavailable);

        var page = await Find(GisMtReceiptQuery.Pending(organisationInn, createdAfter, bookmark, limit));
        if (page.IsFailure)
            return Result.Failure<GisMtReceiptPendingPage>(page.Error);

        return Result.Success(new GisMtReceiptPendingPage
        {
            Rows = page.Value.Rows,
            Bookmark = page.Value.Bookmark ?? string.Empty
        });
    }

    /// <summary>
    /// Ждущие статус акты на страницу экрана. Окончательный статус отсекается после чтения,
    /// поэтому страницы CouchDB листаются закладкой, пока не наберётся pageSize.
    /// </summary>
    public async Task<Result<List<GisMtReceiptEntity>>> SearchAwaitingGisMt(
        string organisationInn,
        DateTime? before,
        int pageSize)
    {
        if (!_appState.DbState())
            return Result.Failure<List<GisMtReceiptEntity>>(DatabaseUnavailable);

        const int pageLimit = 100;
        var size = Math.Max(1, pageSize);
        var rows = new List<GisMtReceiptEntity>();
        string? bookmark = null;

        for (var page = 0; page < GisMtReceiptRules.StatusCheckMaxPages; page++)
        {
            var found = await Find(GisMtReceiptQuery.Awaiting(
                organisationInn,
                before,
                bookmark,
                pageLimit));
            if (found.IsFailure)
                return Result.Failure<List<GisMtReceiptEntity>>(found.Error);

            rows.AddRange(found.Value.Rows
                .Where(GisMtReceiptRules.AwaitsGisMtStatus)
                .Take(size - rows.Count));

            var next = found.Value.Bookmark;
            if (rows.Count >= size
                || found.Value.Rows.Count < pageLimit
                || string.IsNullOrEmpty(next)
                || next == bookmark)
                break;

            bookmark = next;
        }

        return Result.Success(rows);
    }

    private async Task<Result<List<GisMtReceiptEntity>>> ByStatus(string organisationInn, string status)
    {
        if (!_appState.DbState())
            return Result.Failure<List<GisMtReceiptEntity>>(DatabaseUnavailable);

        const int limit = 100;
        var rows = new List<GisMtReceiptEntity>();
        string? bookmark = null;

        while (true)
        {
            var page = await Find(GisMtReceiptQuery.Active(
                organisationInn,
                status,
                bookmark,
                limit));
            if (page.IsFailure)
                return Result.Failure<List<GisMtReceiptEntity>>(page.Error);

            rows.AddRange(page.Value.Rows);
            var next = page.Value.Bookmark;
            if (page.Value.Rows.Count < limit || string.IsNullOrEmpty(next) || next == bookmark)
                break;

            bookmark = next;
        }

        return Result.Success(rows);
    }

    /// <summary>
    /// _find с закладкой. QueryAsync её не отдаёт, а страница без закладки повторила бы первые сто актов.
    /// </summary>
    private async Task<Result<GisMtReceiptQuery.Batch>> Find(Dictionary<string, object> query)
    {
        try
        {
            using var response = await _database.NewRequest()
                .AppendPathSegment("_find")
                .PostJsonAsync(query);
            var json = await response.Content.ReadAsStringAsync();
            var found = JsonSerializer.Deserialize<FindBody>(json, JsonSerializerOptions.Web);
            var rows = found?.Docs?
                .Where(doc => doc.Data is not null)
                .Select(doc => doc.Data)
                .ToList() ?? [];

            return Result.Success(new GisMtReceiptQuery.Batch(rows, found?.Bookmark));
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Не удалось прочитать акты");
            return Result.Failure<GisMtReceiptQuery.Batch>("Ошибка запроса к БД");
        }
    }

    private sealed class FindBody
    {
        public List<UniversalDocument<GisMtReceiptEntity>>? Docs { get; set; }

        public string? Bookmark { get; set; }
    }
}
