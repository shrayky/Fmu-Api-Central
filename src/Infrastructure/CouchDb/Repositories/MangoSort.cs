namespace CouchDb.Repositories;

/// <summary>
/// Равенства в sort стоят перед полем сортировки и в том же порядке, что поля индекса, одно направление.
/// Иначе CouchDB отвечает no_usable_index.
/// </summary>
internal static class MangoSort
{
    public static Dictionary<string, object> GreaterThanNull() =>
        new() { ["$gt"] = null! };

    public static void Text(
        Dictionary<string, object> selector,
        List<Dictionary<string, string>> sort,
        string field,
        string? value,
        string direction)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        selector[field] = value;
        sort.Add(new Dictionary<string, string> { [field] = direction });
    }

    public static Dictionary<string, object> Page(
        Dictionary<string, object> selector,
        List<Dictionary<string, string>> sort,
        string sortField,
        object sortValue,
        string direction,
        int skip,
        int limit)
    {
        selector[sortField] = sortValue;
        sort.Add(new Dictionary<string, string> { [sortField] = direction });

        return new Dictionary<string, object>
        {
            ["selector"] = selector,
            ["sort"] = sort.ToArray(),
            ["skip"] = skip,
            ["limit"] = limit
        };
    }
}
