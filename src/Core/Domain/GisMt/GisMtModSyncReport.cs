using System.Text.Json.Serialization;

namespace Domain.GisMt;

/// <summary>
/// Итог синхронизации МОД: сколько адресов добавлено, сколько уже были, короткие ошибки по парам.
/// </summary>
public sealed class GisMtModSyncReport
{
    [JsonPropertyName("added")]
    public int Added { get; set; }

    [JsonPropertyName("skipped")]
    public int Skipped { get; set; }

    [JsonPropertyName("errors")]
    public List<string> Errors { get; set; } = [];
}
