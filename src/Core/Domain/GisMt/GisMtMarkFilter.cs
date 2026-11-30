namespace Domain.GisMt;

/// <summary>
/// Отбор марок остатка для вкладки «Остатки»: просроченность и нахождение в обороте.
/// </summary>
public static class GisMtMarkFilter
{
    public const string IntroducedStatus = "INTRODUCED";

    /// <summary>
    /// Пустые коды ранней загрузки на экран не попадают: у них нет ни GTIN, ни sGTIN.
    /// </summary>
    public static bool Shown(
        Entity.GisMtMarkEntity mark,
        string? expired,
        string? introduced,
        DateTime utcNow) =>
        (!string.IsNullOrEmpty(mark.Gtin) || !string.IsNullOrEmpty(mark.SGtin))
        && Match(mark, expired, introduced, utcNow);

    /// <summary>
    /// Значения фильтра: yes, no или all (пустое значение тоже all).
    /// </summary>
    public static bool Match(
        Entity.GisMtMarkEntity mark,
        string? expired,
        string? introduced,
        DateTime utcNow)
    {
        var inCirculation = string.Equals(mark.Status, IntroducedStatus, StringComparison.OrdinalIgnoreCase);
        var isExpired = mark.ExpireDate.HasValue && mark.ExpireDate.Value < utcNow;

        return MatchFlag(expired, isExpired) && MatchFlag(introduced, inCirculation);
    }

    /// <summary>
    /// Название товара из каталога; неизвестный GTIN показывается самим кодом.
    /// </summary>
    public static string Name(string gtin, IEnumerable<GtinCatalogEntity> catalog)
    {
        var row = catalog.FirstOrDefault(item => item.Gtin == gtin);

        return string.IsNullOrWhiteSpace(row?.Name) ? gtin : row.Name;
    }

    private static bool MatchFlag(string? value, bool actual)
    {
        var flag = (value ?? string.Empty).Trim().ToLowerInvariant();

        return flag switch
        {
            "yes" => actual,
            "no" => !actual,
            _ => true
        };
    }
}
