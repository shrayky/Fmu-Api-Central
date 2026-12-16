using System.Text.Json.Serialization;

namespace Domain.Configuration.Options;

public class ServerSettings
{
    public const int DefaultProductGroupsIntervalMinutes = 60;
    public const int DefaultRequestRetentionDays = 1;
    public const int DefaultFailedRequestRetentionDays = 7;
    public const int DefaultReceiptLines = 10000;
    public const int DefaultGisMtTrueApiTimeoutSeconds = 180;
    public const int DefaultGisMtTokenTimeoutSeconds = 30;

    /// <summary>
    /// Потолок таймаута: больше часа значение только растягивает зависший запрос.
    /// </summary>
    public const int MaxGisMtTimeoutSeconds = 3600;

    [JsonPropertyName("apiIpPort")]
    public int ApiIpPort { get; set; } = 2579;

    [JsonPropertyName("productGroupsIntervalMinutes")]
    public int ProductGroupsIntervalMinutes { get; set; } = DefaultProductGroupsIntervalMinutes;

    [JsonPropertyName("gisMtRequestRetentionDays")]
    public int GisMtRequestRetentionDays { get; set; } = DefaultRequestRetentionDays;

    [JsonPropertyName("gisMtFailedRequestRetentionDays")]
    public int GisMtFailedRequestRetentionDays { get; set; } = DefaultFailedRequestRetentionDays;

    [JsonPropertyName("gisMtReceiptLines")]
    public int GisMtReceiptLines { get; set; } = DefaultReceiptLines;

    [JsonPropertyName("gisMtTrueApiTimeoutSeconds")]
    public int GisMtTrueApiTimeoutSeconds { get; set; } = DefaultGisMtTrueApiTimeoutSeconds;

    [JsonPropertyName("gisMtTokenTimeoutSeconds")]
    public int GisMtTokenTimeoutSeconds { get; set; } = DefaultGisMtTokenTimeoutSeconds;

    [JsonPropertyName("corsOrigins")]
    public List<string> CorsOrigins { get; set; } = [];

    [JsonPropertyName("trustedProxies")]
    public List<string> TrustedProxies { get; set; } = [];

    [JsonPropertyName("publicAddress")]
    public string PublicAddress { get; set; } = string.Empty;

    /// <summary>
    /// Если выключено, форма входа скрывает адрес и ходит на publicAddress или origin страницы.
    /// </summary>
    [JsonPropertyName("allowDifferentServersAuth")]
    public bool AllowDifferentServersAuth { get; set; } = true;

    /// <summary>
    /// Уже сохранённый ноль не должен останавливать опрос товарных групп: он считается часом.
    /// </summary>
    public int GroupsInterval() =>
        ProductGroupsIntervalMinutes < 1 ? DefaultProductGroupsIntervalMinutes : ProductGroupsIntervalMinutes;

    /// <summary>
    /// Сколько хранится успешный вызов True API: ноль и меньше — сутки.
    /// </summary>
    public TimeSpan RequestRetention() =>
        TimeSpan.FromDays(GisMtRequestRetentionDays < 1 ? DefaultRequestRetentionDays : GisMtRequestRetentionDays);

    /// <summary>
    /// Сколько хранится вызов True API с ошибкой: ноль и меньше — семь суток.
    /// </summary>
    public TimeSpan FailedRequestRetention() =>
        TimeSpan.FromDays(GisMtFailedRequestRetentionDays < 1 ? DefaultFailedRequestRetentionDays : GisMtFailedRequestRetentionDays);

    /// <summary>
    /// Строк в одном акте. Ноль не должен собирать пустой документ: он считается 10000.
    /// </summary>
    public int ReceiptLines() =>
        GisMtReceiptLines < 1 ? DefaultReceiptLines : GisMtReceiptLines;

    /// <summary>
    /// Сколько ждать ответа True API на один запрос: пачка cises/info на 1000 кодов
    /// в 30 секунд не укладывается. Ноль и меньше — 180 секунд, больше часа — час.
    /// </summary>
    public TimeSpan TrueApiTimeout() =>
        Timeout(GisMtTrueApiTimeoutSeconds, DefaultGisMtTrueApiTimeoutSeconds);

    /// <summary>
    /// Сколько ждать ответа при получении токена. Ноль и меньше — 30 секунд, больше часа — час.
    /// </summary>
    public TimeSpan TokenTimeout() =>
        Timeout(GisMtTokenTimeoutSeconds, DefaultGisMtTokenTimeoutSeconds);

    private static TimeSpan Timeout(int seconds, int fallback) =>
        TimeSpan.FromSeconds(seconds < 1 ? fallback : Math.Min(seconds, MaxGisMtTimeoutSeconds));
}
