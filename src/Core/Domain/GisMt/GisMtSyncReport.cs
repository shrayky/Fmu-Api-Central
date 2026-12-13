namespace Domain.GisMt;

/// <summary>
/// Итог прохода по организации: сколько документов загружено, сколько марок сохранено и текст ошибки прохода.
/// </summary>
public sealed class GisMtSyncReport
{
    public int DocumentsLoaded { get; set; }

    public int MarksSaved { get; set; }

    /// <summary>
    /// Сколько списанных марок со статусом INTRODUCED проход сверил через cises/info.
    /// </summary>
    public int MarksSoldChecked { get; set; }

    /// <summary>
    /// Сколько пометок «списана» снято: Честный знак снова ответил INTRODUCED.
    /// </summary>
    public int MarksSoldCleared { get; set; }

    /// <summary>
    /// Сколько непроданных INTRODUCED не попало в поиск остатков и было дочитано через cises/info.
    /// </summary>
    public int MarksMissedChecked { get; set; }

    /// <summary>
    /// Сколько дочитанных марок получили статус, отличный от INTRODUCED.
    /// </summary>
    public int MarksStatusChanged { get; set; }

    /// <summary>
    /// Сколько актов проверено в ГИС МТ в этом проходе.
    /// </summary>
    public int StatusesChecked { get; set; }

    /// <summary>
    /// Сколько отправленных актов с неокончательным статусом отобрано для опроса.
    /// </summary>
    public int StatusesAwaiting { get; set; }

    /// <summary>
    /// Сколько отправленных актов пропущено: статус ГИС МТ уже окончательный.
    /// </summary>
    public int StatusesSkippedFinal { get; set; }

    /// <summary>
    /// Сколько просроченных марок нашёл проход до сверки с оборотом и упаковками.
    /// </summary>
    public int MarksExpired { get; set; }

    /// <summary>
    /// Сколько кодов сверка с оборотом не пустила в акт.
    /// </summary>
    public int MarksGone { get; set; }

    /// <summary>
    /// Сколько упаковок убрано, потому что их вложение уже в том же подборе.
    /// </summary>
    public int MarksPackages { get; set; }

    /// <summary>
    /// Сколько просроченных кодов уже лежит в отправляемом акте и в новый черновик не берётся.
    /// </summary>
    public int MarksSending { get; set; }

    /// <summary>
    /// Сколько марок записано в черновики этого прохода.
    /// </summary>
    public int MarksAdded { get; set; }

    public int ReceiptsCreated { get; set; }

    public int ReceiptsSent { get; set; }

    /// <summary>
    /// Итог словами вместо счётчиков: например, автосписание выключено и считать нечего.
    /// </summary>
    public string Note { get; set; } = string.Empty;

    public string Error { get; set; } = string.Empty;
}
