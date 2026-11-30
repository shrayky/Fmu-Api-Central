using System.Text.Json.Serialization;

namespace Application.Configuration.DTO;

/// <summary>
/// Доступность раздела «ГИС МТ» для меню: пункт виден, если хотя бы у одной организации включён True API.
/// </summary>
public sealed class GisMtWorkspaceView
{
    [JsonPropertyName("enable")]
    public bool Enable { get; set; }
}
