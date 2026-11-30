using CSharpFunctionalExtensions;
using Domain.Entitys.SettingsSchema;

namespace Domain.GisMt;

/// <summary>
/// Строка общей таблицы документов: УПД и акт в одном списке.
/// Date — дата документа для экрана, LoadedAt — время загрузки: по нему идут порядок и курсор.
/// У акта Status — код, StatusLabel — подпись на экране.
/// </summary>
public sealed class GisMtDocumentLine
{
    public string Kind { get; init; } = string.Empty;

    public string Id { get; init; } = string.Empty;

    public string Number { get; init; } = string.Empty;

    public DateTime Date { get; init; }

    public DateTime LoadedAt { get; init; }

    public string Status { get; init; } = string.Empty;

    public string StatusLabel { get; init; } = string.Empty;

    /// <summary>
    /// Статус обработки акта в ГИС МТ; у входящего УПД пусто — его статус уже лежит в Status.
    /// </summary>
    public string GisMtStatus { get; init; } = string.Empty;

    public string GisMtStatusLabel { get; init; } = string.Empty;

    public int MarksCount { get; init; }

    public string OrganisationInn { get; init; } = string.Empty;

    public string ProductGroup { get; init; } = string.Empty;

    /// <summary>
    /// Название группы для показа: в документе хранится имя API, в таблице — русское.
    /// </summary>
    public string ProductGroupName => TrueApiProductGroupCatalog.TitleByName(ProductGroup);
}

/// <summary>
/// Сборка страницы документов без номера страницы: курсор — дата и номер последней показанной строки.
/// </summary>
public static class GisMtDocumentPage
{
    public static bool MatchesStatus(string storedStatus, string? filter) =>
        string.IsNullOrWhiteSpace(filter)
        || string.Equals(storedStatus, filter.Trim(), StringComparison.Ordinal);

    public static List<GisMtDocumentLine> Merge(
        IEnumerable<GisMtDocumentLine> upd,
        IEnumerable<GisMtDocumentLine> receipts,
        DateTime? before,
        string? beforeNumber,
        int pageSize)
    {
        var size = pageSize < 1 ? 1 : pageSize;

        return upd.Concat(receipts)
            .Where(row => OlderThan(row, before, beforeNumber))
            .OrderByDescending(row => row.LoadedAt)
            .ThenBy(row => row.Number, StringComparer.Ordinal)
            .Take(size)
            .ToList();
    }

    /// <summary>
    /// Пустой список на экране читается как «документов нет». Ошибка CouchDB им не является.
    /// </summary>
    public static Result<List<GisMtDocumentLine>> Open(
        Result<IEnumerable<GisMtDocumentLine>> documents,
        Result<IEnumerable<GisMtDocumentLine>> receipts,
        DateTime? before,
        string? beforeNumber,
        int pageSize)
    {
        if (documents.IsFailure)
            return Result.Failure<List<GisMtDocumentLine>>(documents.Error);

        if (receipts.IsFailure)
            return Result.Failure<List<GisMtDocumentLine>>(receipts.Error);

        return Result.Success(Merge(documents.Value, receipts.Value, before, beforeNumber, pageSize));
    }

    /// <summary>
    /// Строка уже показана, если она новее границы или на той же дате её номер не больше курсора.
    /// Номер сравнивается здесь: второй диапазон в одном запросе CouchDB не считает.
    /// </summary>
    private static bool OlderThan(GisMtDocumentLine row, DateTime? before, string? beforeNumber)
    {
        if (before == null)
            return true;

        if (row.LoadedAt < before.Value)
            return true;

        if (row.LoadedAt > before.Value)
            return false;

        return string.Compare(row.Number, beforeNumber ?? string.Empty, StringComparison.Ordinal) > 0;
    }
}
