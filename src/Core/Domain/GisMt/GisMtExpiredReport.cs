using System.Globalization;
using System.Text;
using Domain.GisMt.Entity;

namespace Domain.GisMt;

/// <summary>
/// Строка краткого отчёта: сколько просроченных марок у организации в одной товарной группе.
/// </summary>
public sealed class GisMtExpiredTotal
{
    public string OrganisationInn { get; init; } = string.Empty;

    public string ProductGroup { get; init; } = string.Empty;

    public int Count { get; init; }
}

/// <summary>
/// Строка полного отчёта. GTIN нет: он уже входит в КИ и sGTIN.
/// </summary>
public sealed class GisMtExpiredMarkRow
{
    public string OrganisationInn { get; init; } = string.Empty;

    public string ProductGroup { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// sGTIN, а если Честный знак его не отдал — код идентификации.
    /// </summary>
    public string Code { get; init; } = string.Empty;

    public DateTime? ExpireDate { get; init; }
}

/// <summary>
/// Сводит уже отобранные просроченные марки в краткий и полный отчёты.
/// Отбор по сроку, обороту и фильтрам делает запрос к остаткам.
/// </summary>
public static class GisMtExpiredReport
{
    public static List<GisMtExpiredTotal> Totals(IEnumerable<GisMtMarkEntity> marks) =>
        marks
            .GroupBy(mark => (Inn: mark.OrganisationInn ?? string.Empty, Group: mark.ProductGroup ?? string.Empty))
            .Select(group => new GisMtExpiredTotal
            {
                OrganisationInn = group.Key.Inn,
                ProductGroup = group.Key.Group,
                Count = group.Count()
            })
            .OrderBy(row => row.OrganisationInn, StringComparer.Ordinal)
            .ThenBy(row => row.ProductGroup, StringComparer.Ordinal)
            .ToList();

    public static List<GisMtExpiredMarkRow> Lines(IEnumerable<GisMtMarkEntity> marks) =>
        marks
            .Select(mark => new GisMtExpiredMarkRow
            {
                OrganisationInn = mark.OrganisationInn ?? string.Empty,
                ProductGroup = mark.ProductGroup ?? string.Empty,
                Name = mark.ProductName ?? string.Empty,
                Code = string.IsNullOrWhiteSpace(mark.SGtin) ? mark.Cis ?? string.Empty : mark.SGtin,
                ExpireDate = mark.ExpireDate
            })
            .OrderBy(row => row.OrganisationInn, StringComparer.Ordinal)
            .ThenBy(row => row.ProductGroup, StringComparer.Ordinal)
            .ThenBy(row => row.ExpireDate)
            .ThenBy(row => row.Code, StringComparer.Ordinal)
            .ToList();
}

/// <summary>
/// Страница марок одной группы. В окно не отдаётся вся группа: она может не поместиться в таблицу.
/// </summary>
public sealed class GisMtExpiredSlice
{
    public List<GisMtMarkEntity> Rows { get; init; } = [];

    public int Total { get; init; }
}

/// <summary>
/// Страница полного отчёта для окна.
/// </summary>
public sealed class GisMtExpiredMarkPage
{
    public List<GisMtExpiredMarkRow> Rows { get; init; } = [];

    public int Total { get; init; }

    public int Skip { get; init; }

    public bool HasMore { get; init; }
}

/// <summary>
/// Текст файла одной группы. Окно файл не разбирает: браузер только сохраняет его.
/// </summary>
public static class GisMtExpiredReportFile
{
    public static string Csv(
        string title,
        string formedAt,
        string organization,
        string group,
        IEnumerable<GisMtExpiredMarkRow> rows)
    {
        var builder = new StringBuilder();
        builder.AppendLine(title ?? string.Empty);
        builder.AppendLine($"Дата формирования: {formedAt}");
        builder.AppendLine($"Организация: {organization}");
        builder.AppendLine($"Товарная группа: {group}");
        builder.AppendLine();
        builder.AppendLine(string.Join(';', Headers));

        foreach (var row in rows)
            builder.AppendLine(string.Join(';', Row(organization, group, row).Select(Cell)));

        return builder.ToString();
    }

    public static IReadOnlyList<string> Headers { get; } =
        ["Организация", "Товарная группа", "Название", "Код", "Срок годности"];

    public static string[] Row(string organization, string group, GisMtExpiredMarkRow row) =>
    [
        organization ?? string.Empty,
        group ?? string.Empty,
        row.Name ?? string.Empty,
        row.Code ?? string.Empty,
        row.ExpireDate is null
            ? string.Empty
            : row.ExpireDate.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
    ];

    private static string Cell(string value)
    {
        var text = value ?? string.Empty;
        if (text.Contains(';') || text.Contains('"') || text.Contains('\n') || text.Contains('\r'))
            return "\"" + text.Replace("\"", "\"\"") + "\"";

        return text;
    }
}
