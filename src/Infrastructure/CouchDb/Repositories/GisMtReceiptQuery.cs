using CSharpFunctionalExtensions;
using Domain.GisMt;

namespace CouchDb.Repositories;

/// <summary>
/// Страница актов. Равенства organisationInn и status стоят в sort перед data.createdAt.
/// </summary>
public static class GisMtReceiptQuery
{
    public static Dictionary<string, object> Search(
        string organisationInn,
        string status,
        DateTime? before,
        int pageSize)
    {
        var selector = new Dictionary<string, object>();
        var sort = new List<Dictionary<string, string>>();
        MangoSort.Text(selector, sort, "data.organisationInn", organisationInn, "desc");
        MangoSort.Text(selector, sort, "data.status", status, "desc");

        return MangoSort.Page(
            selector,
            sort,
            "data.createdAt",
            before.HasValue
                ? new Dictionary<string, object> { ["$lte"] = before.Value }
                : MangoSort.GreaterThanNull(),
            "desc",
            0,
            pageSize);
    }

    /// <summary>
    /// Отправленные акты организации за окно опроса. Порядок и граница — по data.createdAt,
    /// равенства organisationInn и status стоят в начале индекса.
    /// </summary>
    public static Dictionary<string, object> Pending(
        string organisationInn,
        DateTime createdAfter,
        string? bookmark,
        int limit) =>
        Sent(
            organisationInn,
            new Dictionary<string, object> { ["$gte"] = createdAfter },
            bookmark,
            limit);

    /// <summary>
    /// Отправленные акты для отбора «ожидают статус»: тот же индекс, верхняя граница createdAt
    /// и закладка следующей страницы.
    /// </summary>
    public static Dictionary<string, object> Awaiting(
        string organisationInn,
        DateTime? before,
        string? bookmark,
        int limit) =>
        Sent(
            organisationInn,
            before.HasValue
                ? new Dictionary<string, object> { ["$lte"] = before.Value }
                : MangoSort.GreaterThanNull(),
            bookmark,
            limit);

    private static Dictionary<string, object> Sent(
        string organisationInn,
        object createdAt,
        string? bookmark,
        int limit)
    {
        var selector = new Dictionary<string, object>();
        var sort = new List<Dictionary<string, string>>();
        MangoSort.Text(selector, sort, "data.organisationInn", organisationInn, "desc");
        MangoSort.Text(selector, sort, "data.status", GisMtReceiptStatus.Sent, "desc");

        var query = MangoSort.Page(
            selector,
            sort,
            "data.createdAt",
            createdAt,
            "desc",
            0,
            limit);

        if (!string.IsNullOrEmpty(bookmark))
            query["bookmark"] = bookmark;

        return query;
    }

    public sealed record Batch(List<GisMtReceiptEntity> Rows, string? Bookmark);

    public static Dictionary<string, object> Active(
        string organisationInn,
        string status,
        string? bookmark,
        int limit)
    {
        var selector = new Dictionary<string, object>();
        var sort = new List<Dictionary<string, string>>();
        MangoSort.Text(selector, sort, "data.organisationInn", organisationInn, "desc");
        MangoSort.Text(selector, sort, "data.status", status, "desc");

        var query = MangoSort.Page(
            selector,
            sort,
            "data.createdAt",
            MangoSort.GreaterThanNull(),
            "desc",
            0,
            limit);

        if (!string.IsNullOrEmpty(bookmark))
            query["bookmark"] = bookmark;

        return query;
    }

    public static async Task<Result<List<string>>> ReadCises(
        Func<string, string?, int, Task<Result<Batch>>> fetch)
    {
        const int limit = 100;
        var codes = new List<string>();

        foreach (var status in new[] { GisMtReceiptStatus.Draft, GisMtReceiptStatus.Sending })
        {
            string? bookmark = null;

            while (true)
            {
                var page = await fetch(status, bookmark, limit);
                if (page.IsFailure)
                    return Result.Failure<List<string>>(page.Error);

                codes.AddRange(page.Value.Rows
                    .SelectMany(receipt => receipt.Lines)
                    .Select(line => line.Cis)
                    .Where(cis => !string.IsNullOrEmpty(cis)));

                var next = page.Value.Bookmark;
                if (page.Value.Rows.Count < limit || string.IsNullOrEmpty(next) || next == bookmark)
                    break;

                bookmark = next;
            }
        }

        return Result.Success(codes
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList());
    }
}
