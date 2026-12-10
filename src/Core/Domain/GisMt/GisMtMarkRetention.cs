using Domain.GisMt.Entity;

namespace Domain.GisMt;

/// <summary>
/// Хранение марок остатка: что можно удалять по сроку хранения.
/// </summary>
public static class GisMtMarkRetention
{
    /// <summary>
    /// Марка вышла из оборота: проданная или со статусом, отличным от INTRODUCED.
    /// Просроченная марка в обороте остаётся: её берёт акт списания.
    /// Пустой статус не считается выбытием — Честный знак его не подтвердил.
    /// </summary>
    public static bool OutOfCirculation(GisMtMarkEntity mark)
    {
        if (mark.Sold)
            return true;

        var status = mark.Status?.Trim() ?? string.Empty;
        if (status.Length == 0)
            return false;

        return !string.Equals(status, GisMtMarkFilter.IntroducedStatus, StringComparison.OrdinalIgnoreCase);
    }
}
