using Domain.Entitys.SettingsSchema;

namespace Domain.Configuration.Options;

/// <summary>
/// Выбирает действующее расписание загрузки обновлений и проверяет, входит ли текущее время в интервалы.
/// Пустой список при включённом ограничении разрешает загрузку в любое время.
/// </summary>
public static class UpdateDownloadSchedule
{
    public static bool IsAllowedNow(
        bool restrictOutsideSchedule,
        IReadOnlyList<ScheduleTimeInterval> intervals,
        TimeOnly? now = null)
    {
        if (!restrictOutsideSchedule)
            return true;

        if (intervals.Count == 0)
            return true;

        var current = now ?? TimeOnly.FromDateTime(DateTime.Now);

        return intervals.Any(interval =>
            current >= interval.BeginTime && current <= interval.EndTime);
    }

    public static ResolvedUpdateSchedule Resolve(
        SoftwareUpdateSettings global,
        UpdateScheduleSettings? schema)
    {
        if (schema is { IndividualSchedule: true })
        {
            return new ResolvedUpdateSchedule(true, schema.SchedulerUpdateDownload ?? []);
        }

        return new ResolvedUpdateSchedule(
            global.RestrictUpdatesOutsideSchedule,
            global.SchedulerUpdateDownload);
    }
}

public readonly record struct ResolvedUpdateSchedule(
    bool RestrictOutsideSchedule,
    IReadOnlyList<ScheduleTimeInterval> Intervals)
{
    public bool IsAllowedNow(TimeOnly? now = null)
        => UpdateDownloadSchedule.IsAllowedNow(RestrictOutsideSchedule, Intervals, now);
}
