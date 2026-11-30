using CSharpFunctionalExtensions;

namespace CouchDb.Repositories;

/// <summary>
/// Окно _find по дате. Номер строки в селектор не входит: второй диапазон CouchDB не считает.
/// Пока ответ короче лимита или в нём уже есть следующая страница старше граничной даты,
/// окно не расширяется. Иначе лимит удваивается и забирает хвост той же даты.
/// </summary>
public static class MangoWindow
{
    public static async Task<Result<List<T>>> Read<T>(
        DateTime? before,
        int pageSize,
        Func<int, Task<Result<List<T>>>> fetch,
        Func<T, DateTime> moment)
    {
        var size = pageSize < 1 ? 1 : pageSize;
        var limit = size;

        while (true)
        {
            var page = await fetch(limit);
            if (page.IsFailure)
                return page;

            var next = NextLimit(page.Value.Select(moment).ToList(), before, size, limit);
            if (next == 0 || next <= limit)
                return page;

            limit = next;
        }
    }

    public static int NextLimit(IReadOnlyList<DateTime> dates, DateTime? before, int pageSize, int fetched)
    {
        if (fetched < 1)
            return Math.Max(pageSize, 1);

        if (dates.Count < fetched)
            return 0;

        if (before is null)
        {
            if (dates.Count == 0)
                return 0;

            var oldest = dates.Min();
            if (dates.Count(date => date > oldest) >= pageSize)
                return 0;
        }
        else if (dates.Count(date => date < before.Value) >= pageSize)
        {
            return 0;
        }

        var grown = fetched * 2;
        return grown > fetched ? grown : fetched + Math.Max(pageSize, 1);
    }
}
