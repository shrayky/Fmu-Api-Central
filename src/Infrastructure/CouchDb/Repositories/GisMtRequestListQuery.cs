using Domain.GisMt;

namespace CouchDb.Repositories;

/// <summary>
/// Страница журнала True API. Равенства organizationId, method и completed стоят в sort перед data.createdAt.
/// </summary>
public static class GisMtRequestListQuery
{
    public static Dictionary<string, object> Page(GisMtRequestQuery query)
    {
        var selector = new Dictionary<string, object>();
        var sort = new List<Dictionary<string, string>>();
        MangoSort.Text(selector, sort, "data.organizationId", query.OrganizationId, "desc");
        MangoSort.Text(selector, sort, "data.method", query.Method, "desc");

        if (query.Completed.HasValue)
        {
            selector["data.completed"] = query.Completed.Value;
            sort.Add(new Dictionary<string, string> { ["data.completed"] = "desc" });
        }

        var range = new Dictionary<string, object>();
        if (query.From.HasValue)
            range["$gte"] = query.From.Value.ToUnixTimeSeconds();

        if (query.To.HasValue)
            range["$lte"] = query.To.Value.ToUnixTimeSeconds();

        if (range.Count == 0)
            range["$gt"] = null!;

        var limit = Math.Max(1, query.Limit);
        return MangoSort.Page(
            selector,
            sort,
            "data.createdAt",
            range,
            "desc",
            Math.Max(0, query.Skip),
            limit + 1);
    }
}
