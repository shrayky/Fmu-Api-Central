namespace Domain.GisMt;

/// <summary>
/// Расписание циклов ГИС МТ: ежедневный запуск в заданное локальное время и запуск по интервалу.
/// </summary>
public static class GisMtSchedule
{
    /// <summary>
    /// Ежедневное время наступило, а сегодня ещё не запускались.
    /// </summary>
    public static bool Due(TimeOnly time, DateOnly? lastRunLocalDate, DateTime nowLocal)
    {
        var today = DateOnly.FromDateTime(nowLocal);
        if (lastRunLocalDate == today)
            return false;

        return TimeOnly.FromDateTime(nowLocal) >= time;
    }

    /// <summary>
    /// Прошлого запуска не было или с него прошло не меньше интервала.
    /// </summary>
    public static bool IntervalDue(DateTime? lastRunUtc, int intervalMinutes, DateTime utcNow)
    {
        if (lastRunUtc is null)
            return true;

        var interval = TimeSpan.FromMinutes(Math.Max(intervalMinutes, 1));

        return utcNow - lastRunUtc.Value >= interval;
    }

    /// <summary>
    /// Когда наступит следующий ежедневный запуск в это время: сегодня, если время ещё впереди, иначе завтра.
    /// </summary>
    public static DateTime NextDaily(TimeOnly time, DateTime nowLocal)
    {
        var today = nowLocal.Date.Add(time.ToTimeSpan());

        return today > nowLocal ? today : today.AddDays(1);
    }

    /// <summary>
    /// Когда наступит следующий запуск по интервалу от текущего момента.
    /// </summary>
    public static DateTime NextInterval(DateTime utcNow, int intervalMinutes) =>
        utcNow.AddMinutes(Math.Max(intervalMinutes, 1));

    /// <summary>
    /// День прохода закрывается только пустой ошибкой: текст сбоя оставляет сутки открытыми.
    /// </summary>
    public static bool Stamp(string? error) => string.IsNullOrWhiteSpace(error);
}
