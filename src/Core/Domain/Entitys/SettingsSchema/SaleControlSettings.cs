using System.Text.Json.Serialization;

namespace Domain.Entitys.SettingsSchema;

/// <summary>
/// Контроль продаж схемы: проверка маркировки по EAN и повторная проверка запрошенных марок.
/// </summary>
public class SaleControlSettings
{
    [JsonPropertyName("checkMarkingRequiredByEan")]
    public bool CheckMarkingRequiredByEan { get; set; } = true;

    [JsonPropertyName("recheckRequestedMarksEnabled")]
    public bool RecheckRequestedMarksEnabled { get; set; }

    [JsonPropertyName("recheckRequestedMarksTime")]
    public TimeOnly RecheckRequestedMarksTime { get; set; } = new(10, 0);
}
