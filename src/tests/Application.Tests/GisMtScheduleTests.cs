using Domain.GisMt;

namespace Application.Tests;

public class GisMtScheduleTests
{
    private static readonly DateTime Now = new(2026, 11, 18, 2, 0, 0, DateTimeKind.Local);

    /// <summary>
    /// Вчерашний запуск и наступившее время списания — пора.
    /// </summary>
    [Fact]
    public void Вчерашний_запуск_и_наступившее_время_дают_пора()
    {
        var yesterday = DateOnly.FromDateTime(Now).AddDays(-1);

        Assert.True(GisMtSchedule.Due(new TimeOnly(1, 0), yesterday, Now));
    }

    /// <summary>
    /// Сегодня уже запускали — второй раз в тот же день не пора.
    /// </summary>
    [Fact]
    public void Повторный_запуск_в_тот_же_день_не_нужен()
    {
        var today = DateOnly.FromDateTime(Now);

        Assert.False(GisMtSchedule.Due(new TimeOnly(1, 0), today, Now));
    }

    /// <summary>
    /// Время ещё не наступило — не пора.
    /// </summary>
    [Fact]
    public void До_времени_запуска_не_пора()
    {
        var yesterday = DateOnly.FromDateTime(Now).AddDays(-1);

        Assert.False(GisMtSchedule.Due(new TimeOnly(3, 0), yesterday, Now));
    }

    /// <summary>
    /// Интервал: прошлого запуска нет — пора; ровно интервал — пора; на минуту меньше — нет.
    /// </summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(60, true)]
    [InlineData(59, false)]
    public void Интервал_считается_от_прошлого_запуска(int? minutesAgo, bool expected)
    {
        DateTime? lastRun = minutesAgo is int minutes ? Now.AddMinutes(-minutes) : null;

        Assert.Equal(expected, GisMtSchedule.IntervalDue(lastRun, 60, Now));
    }

    /// <summary>
    /// Следующий ежедневный запуск — сегодня, если время ещё впереди, иначе завтра.
    /// </summary>
    [Fact]
    public void Следующий_ежедневный_запуск_сегодня_или_завтра()
    {
        var now = new DateTime(2026, 11, 18, 2, 0, 0);

        Assert.Equal(new DateTime(2026, 11, 18, 5, 0, 0), GisMtSchedule.NextDaily(new TimeOnly(5, 0), now));
        Assert.Equal(new DateTime(2026, 11, 19, 1, 0, 0), GisMtSchedule.NextDaily(new TimeOnly(1, 0), now));
    }

    /// <summary>
    /// День прохода закрывается только пустой ошибкой: текст сбоя оставляет сутки открытыми.
    /// </summary>
    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("нет открытых товарных групп", false)]
    public void День_отмечается_только_без_ошибки(string error, bool expected)
    {
        Assert.Equal(expected, GisMtSchedule.Stamp(error));
    }

    /// <summary>
    /// Следующий запуск по интервалу прибавляет к текущему моменту интервал, но не меньше минуты.
    /// </summary>
    [Fact]
    public void Следующий_запуск_по_интервалу()
    {
        Assert.Equal(Now.AddMinutes(60), GisMtSchedule.NextInterval(Now, 60));
        Assert.Equal(Now.AddMinutes(1), GisMtSchedule.NextInterval(Now, 0));
    }
}
