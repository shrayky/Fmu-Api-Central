using System.Text.Json.Serialization;
using Domain.Configuration.Options;

namespace Domain.Entitys.SettingsSchema;

/// <summary>
/// Индивидуальное расписание загрузки обновлений схемы настроек.
/// </summary>
public class UpdateScheduleSettings
{
    [JsonPropertyName("individualSchedule")]
    public bool IndividualSchedule { get; set; }

    [JsonPropertyName("schedulerUpdateDownload")]
    public List<ScheduleTimeInterval> SchedulerUpdateDownload { get; set; } = [];
}
