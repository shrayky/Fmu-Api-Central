namespace Domain.GisMt;

/// <summary>
/// Статусы обработки акта списания в ГИС МТ из справочника «Статусы документов» и их подписи для интерфейса.
/// </summary>
public static class GisMtCrptStatus
{
    public const string InProgress = "IN_PROGRESS";
    public const string CheckedOk = "CHECKED_OK";
    public const string CheckedNotOk = "CHECKED_NOT_OK";
    public const string ProcessingError = "PROCESSING_ERROR";
    public const string ParseError = "PARSE_ERROR";
    public const string Accepted = "ACCEPTED";
    public const string WaitAcceptance = "WAIT_ACCEPTANCE";

    /// <summary>
    /// Подпись статуса для экрана; неизвестный код возвращается как есть, пустой статус — пустой строкой.
    /// </summary>
    public static string Label(string? status) => (status ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        InProgress => "Проверяется",
        CheckedOk => "Обработан",
        CheckedNotOk => "Обработан с ошибками",
        ProcessingError => "Техническая ошибка",
        ParseError => "Обработан с ошибками",
        Accepted => "Принят",
        WaitAcceptance => "Ожидает приёмку",
        "UNDEFINED" => "Статус не определён",
        "" => string.Empty,
        var other => other
    };

    /// <summary>
    /// Статус окончательный: ГИС МТ уже не изменит его, опрашивать акт дальше не нужно.
    /// </summary>
    public static bool IsFinal(string? status) => (status ?? string.Empty).Trim().ToUpperInvariant() is
        CheckedOk or CheckedNotOk or ParseError or ProcessingError or Accepted;

    /// <summary>
    /// ГИС МТ отказала в обработке акта: коды нужно вернуть в остаток и показать причину.
    /// </summary>
    public static bool IsFailed(string? status) => (status ?? string.Empty).Trim().ToUpperInvariant() is
        CheckedNotOk or ParseError or ProcessingError;
}
