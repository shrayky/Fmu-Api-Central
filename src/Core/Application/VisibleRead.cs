using CSharpFunctionalExtensions;
using Domain.Authentication;

namespace Application;

/// <summary>
/// Страница по нескольким организациям. Skip каждого запроса пропускал бы разные документы,
/// поэтому у каждой организации читается начало, а страница собирается после сортировки.
/// </summary>
internal static class VisibleRead
{
    public static async Task<Result<List<T>>> Page<T>(
        OrganizationWindow window,
        int offset,
        int take,
        Func<string?, int, int, Task<Result<List<T>>>> read,
        Func<T, long> sortAt,
        Func<T, string> id)
    {
        if (window.None)
            return Result.Success(new List<T>());

        if (window.Unrestricted)
            return await read(null, offset, take);

        if (window.Ids.Count == 1)
            return await read(window.Ids[0], offset, take);

        var merged = new List<T>();
        var width = offset + take;
        foreach (var organizationId in window.Ids)
        {
            var part = await read(organizationId, 0, width);
            if (part.IsFailure)
                return part;

            merged.AddRange(part.Value);
        }

        return Result.Success(merged
            .OrderByDescending(sortAt)
            .ThenBy(id, StringComparer.Ordinal)
            .Skip(offset)
            .Take(take)
            .ToList());
    }
}
