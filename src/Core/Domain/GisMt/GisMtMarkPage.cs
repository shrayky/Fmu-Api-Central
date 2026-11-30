namespace Domain.GisMt;

/// <summary>
/// Собирает страницу остатков порциями. Закладка — конец последней целиком прочитанной порции:
/// bookmark CouchDB указывает на конец _find, обрыв посередине пропускает непрочитанные марки.
/// </summary>
public static class GisMtMarkPage
{
    public const int MaxBatches = 10;

    public static async Task<GisMtRowsPage<T>> Collect<T>(
        string? bookmark,
        int limit,
        Func<string?, int, Task<(IReadOnlyList<T> Docs, string Bookmark)>> read,
        Func<T, bool> visible)
    {
        var size = Math.Max(1, limit);
        var rows = new List<T>();
        var cursor = string.IsNullOrEmpty(bookmark) ? null : bookmark;
        var hasMore = false;

        for (var batch = 0; batch < MaxBatches; batch++)
        {
            var chunk = await read(cursor, size);
            if (chunk.Docs.Count == 0)
            {
                hasMore = false;
                break;
            }

            foreach (var item in chunk.Docs)
            {
                if (visible(item))
                    rows.Add(item);
            }

            var advanced = !string.IsNullOrEmpty(chunk.Bookmark) && chunk.Bookmark != cursor;
            if (advanced)
                cursor = chunk.Bookmark;

            hasMore = chunk.Docs.Count == size && advanced;
            if (!hasMore || rows.Count >= size)
                break;
        }

        return new GisMtRowsPage<T>
        {
            Rows = rows,
            Bookmark = cursor ?? "",
            HasMore = hasMore
        };
    }
}
