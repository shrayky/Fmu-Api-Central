using System.Globalization;
using System.Text.Json.Serialization;

namespace Domain.GisMt;

/// <summary>
/// Настройки организации для прямой работы с ГИС МТ: расписание списания и загрузки остатков,
/// интервал опроса УПД и сроки хранения. Уже сохранённые нули и неразобранное время
/// заменяются значениями по умолчанию в <see cref="Normalize"/>.
/// </summary>
public sealed class OrganizationGisMtSettings
{
    public const string DefaultWriteOffTime = "05:00";
    public const string DefaultStockLoadTime = "01:00";
    public const int DefaultDocumentsPollIntervalMinutes = 10;
    public const int DefaultDocumentsSyncDays = 1;
    public const int DefaultMarkRetentionDays = 365;

    [JsonPropertyName("autoWriteOff")]
    public bool AutoWriteOff { get; set; }

    [JsonPropertyName("sendWriteOff")]
    public bool SendWriteOff { get; set; }

    /// <summary>
    /// Загружать входящие УПД по интервалу. Включено по умолчанию: без загрузки документов
    /// остатки и списание работать не с чем.
    /// </summary>
    [JsonPropertyName("loadDocuments")]
    public bool LoadDocuments { get; set; } = true;

    [JsonPropertyName("writeOffTime")]
    public string WriteOffTime { get; set; } = DefaultWriteOffTime;

    [JsonPropertyName("stockLoadTime")]
    public string StockLoadTime { get; set; } = DefaultStockLoadTime;

    [JsonPropertyName("documentsPollIntervalMinutes")]
    public int DocumentsPollIntervalMinutes { get; set; } = DefaultDocumentsPollIntervalMinutes;

    [JsonPropertyName("documentsSyncDays")]
    public int DocumentsSyncDays { get; set; } = DefaultDocumentsSyncDays;

    [JsonPropertyName("markRetentionDays")]
    public int MarkRetentionDays { get; set; } = DefaultMarkRetentionDays;

    /// <summary>
    /// Приводит сохранённые значения к рабочим: ноль и меньше в числах заменяется умолчанием,
    /// время принимается только в виде HH:mm, иначе берётся умолчание.
    /// </summary>
    public void Normalize()
    {
        if (DocumentsPollIntervalMinutes < 1)
            DocumentsPollIntervalMinutes = DefaultDocumentsPollIntervalMinutes;

        if (DocumentsSyncDays < 1)
            DocumentsSyncDays = DefaultDocumentsSyncDays;

        if (MarkRetentionDays < 1)
            MarkRetentionDays = DefaultMarkRetentionDays;

        WriteOffTime = NormalizeClock(WriteOffTime, DefaultWriteOffTime);
        StockLoadTime = NormalizeClock(StockLoadTime, DefaultStockLoadTime);
    }

    private static string NormalizeClock(string? value, string fallback) =>
        TimeOnly.TryParseExact((value ?? "").Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            ? (value ?? "").Trim()
            : fallback;
}
