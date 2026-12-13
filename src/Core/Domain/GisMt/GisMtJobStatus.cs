namespace Domain.GisMt;

/// <summary>
/// Виды фоновых проходов ГИС МТ: код строки вкладки «Фоновые задачи» и её подпись.
/// </summary>
public static class GisMtJobKinds
{
    public const string ProductGroups = "productGroups";
    public const string Documents = "documents";
    public const string Stock = "stock";
    public const string WriteOff = "writeOff";
    public const string ReceiptStatuses = "receiptStatuses";

    private static readonly string[] Ordered =
        [ProductGroups, Documents, Stock, WriteOff, ReceiptStatuses];

    public static IReadOnlyList<string> All => Ordered;

    /// <summary>
    /// Место вида работ в таблице: строки идут в том же порядке, что вкладки раздела.
    /// </summary>
    public static int Order(string kind)
    {
        var index = Array.IndexOf(Ordered, kind);

        return index < 0 ? Ordered.Length : index;
    }

    public static string Title(string kind) => kind switch
    {
        ProductGroups => "Товарные группы",
        Documents => "УПД",
        Stock => "Остатки",
        WriteOff => "Списание",
        ReceiptStatuses => "Статусы актов",
        _ => kind
    };
}

public enum GisMtJobPhase
{
    Running,
    Success,
    Failed,
    NoToken
}

/// <summary>
/// Строка вкладки «Фоновые задачи»: что делает проход сейчас или чем закончился прошлый.
/// </summary>
public sealed class GisMtJobStatusLine
{
    public string Inn { get; init; } = string.Empty;

    public string Kind { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public GisMtJobPhase Phase { get; init; }

    public string State { get; init; } = string.Empty;

    public string Note { get; init; } = string.Empty;

    public string Error { get; init; } = string.Empty;

    public DateTimeOffset At { get; init; }

    /// <summary>
    /// Начало текущего прохода. У ожидающей строки пусто: прошлый проход уже закончился.
    /// </summary>
    public DateTimeOffset? StartedAt { get; init; }

    public DateTimeOffset? NextAt { get; init; }

    public bool IsRunning => Phase == GisMtJobPhase.Running;

    public bool IsSuccess => string.IsNullOrEmpty(Error);
}

/// <summary>
/// Текст строки фоновой задачи. Ошибка и итог прохода остаются в полях строки:
/// экран показывает их вместе с состоянием, а не вместо него.
/// </summary>
public static class GisMtJobStatusText
{
    public static string Format(
        GisMtJobPhase phase,
        DateTimeOffset at,
        DateTimeOffset? startedAt,
        string? note,
        string? error)
    {
        var done = (note ?? string.Empty).Trim();
        var suffix = done.Length == 0 ? string.Empty : $": {done}";

        return phase switch
        {
            GisMtJobPhase.Running => $"Выполняется с {Clock(startedAt ?? at)}{suffix}.",
            GisMtJobPhase.Success => $"Успешно{suffix}.",
            GisMtJobPhase.Failed => Failed(error, done),
            GisMtJobPhase.NoToken => "Ожидает токен True API.",
            _ => string.Empty
        };
    }

    /// <summary>
    /// Итог прохода словами: сначала то, что нашёл проход, затем что с этим сделал.
    /// Нулевые счётчики не показываются: строка «актов 0, марок 0» ничего не объясняет.
    /// </summary>
    public static string Summary(string kind, GisMtSyncReport report)
    {
        if (!string.IsNullOrWhiteSpace(report.Note))
            return report.Note.Trim();

        return kind switch
        {
            GisMtJobKinds.Documents => Count(report.DocumentsLoaded, "документов", report.MarksSaved, "марок"),
            GisMtJobKinds.Stock => Stock(report),
            GisMtJobKinds.ReceiptStatuses => ReceiptStatuses(report),
            GisMtJobKinds.WriteOff => WriteOff(report),
            _ => string.Empty
        };
    }

    /// <summary>
    /// Итог опроса статусов: ожидающие, проверенные и пропущенные финальные. Нулевые ожидающие
    /// и финальные не показываются, а если брать нечего — так и сказано.
    /// </summary>
    private static string ReceiptStatuses(GisMtSyncReport report)
    {
        if (report.StatusesAwaiting == 0
            && report.StatusesSkippedFinal == 0
            && report.StatusesChecked == 0)
            return "ожидающих нет";

        var parts = new List<string>();

        if (report.StatusesAwaiting > 0)
        {
            parts.Add($"ожидают {report.StatusesAwaiting}");
            parts.Add($"проверено {report.StatusesChecked}");
        }

        if (report.StatusesSkippedFinal > 0)
            parts.Add($"пропущено финальных {report.StatusesSkippedFinal}");

        if (report.StatusesAwaiting == 0)
            parts.Add($"проверено {report.StatusesChecked}");

        return string.Join(", ", parts);
    }

    private static string Stock(GisMtSyncReport report)
    {
        var text = $"марок {report.MarksSaved}";

        if (report.MarksMissedChecked > 0)
            text += $", не в загрузке {report.MarksMissedChecked}, статус сменён {report.MarksStatusChanged}";

        if (report.MarksSoldChecked > 0)
            text += $", списанных в обороте {report.MarksSoldChecked}, пометка снята {report.MarksSoldCleared}";

        return text;
    }

    private static string WriteOff(GisMtSyncReport report)
    {
        var parts = new List<string>();

        if (report.MarksExpired > 0)
            parts.Add($"просрочено {report.MarksExpired}");

        if (report.MarksGone > 0)
            parts.Add($"вне оборота {report.MarksGone}");

        if (report.MarksPackages > 0)
            parts.Add($"упаковок {report.MarksPackages}");

        if (report.MarksSending > 0)
            parts.Add($"отправляется {report.MarksSending}");

        if (report.MarksAdded > 0)
            parts.Add($"в черновиках {report.MarksAdded}");

        if (report.ReceiptsCreated > 0)
            parts.Add($"актов {report.ReceiptsCreated}");

        if (report.ReceiptsSent > 0)
            parts.Add($"отправлено актов {report.ReceiptsSent}");

        return parts.Count == 0 ? "просроченных нет" : string.Join(", ", parts);
    }

    private static string Count(int first, string firstLabel, int second, string secondLabel) =>
        $"{firstLabel} {first}, {secondLabel} {second}";

    private static string Failed(string? error, string done)
    {
        var reason = string.IsNullOrWhiteSpace(error) ? "сбой задания" : error.Trim();
        var suffix = done.Length == 0 ? string.Empty : $" За этот запуск: {done}.";

        return $"Ошибка: {reason}.{suffix}";
    }

    private static string Clock(DateTimeOffset value) =>
        value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}
