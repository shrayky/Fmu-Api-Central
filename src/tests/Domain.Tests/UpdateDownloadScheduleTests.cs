using Domain.Configuration.Options;
using Domain.Entitys.SettingsSchema;

namespace Domain.Tests;

public class UpdateDownloadScheduleTests
{
    private static readonly TimeOnly Noon = new(12, 0);

    [Fact]
    public void IsAllowedNow_интервал_содержит_текущее_время()
    {
        var allowed = UpdateDownloadSchedule.IsAllowedNow(
            restrictOutsideSchedule: true,
            [Interval(11, 0, 13, 0)],
            Noon);

        Assert.True(allowed);
    }

    [Fact]
    public void IsAllowedNow_вне_интервалов_запрещает()
    {
        var allowed = UpdateDownloadSchedule.IsAllowedNow(
            restrictOutsideSchedule: true,
            [Interval(21, 0, 23, 59)],
            Noon);

        Assert.False(allowed);
    }

    [Fact]
    public void IsAllowedNow_пустой_список_разрешает()
    {
        var allowed = UpdateDownloadSchedule.IsAllowedNow(
            restrictOutsideSchedule: true,
            [],
            Noon);

        Assert.True(allowed);
    }

    [Fact]
    public void Resolve_индивидуальное_расписание_берёт_интервалы_схемы()
    {
        var global = new SoftwareUpdateSettings
        {
            RestrictUpdatesOutsideSchedule = true,
            SchedulerUpdateDownload = [Interval(1, 0, 2, 0)]
        };
        var schema = new UpdateScheduleSettings
        {
            IndividualSchedule = true,
            SchedulerUpdateDownload = [Interval(21, 0, 23, 59)]
        };

        var resolved = UpdateDownloadSchedule.Resolve(global, schema);

        Assert.True(resolved.RestrictOutsideSchedule);
        var interval = Assert.Single(resolved.Intervals);
        Assert.Equal(new TimeOnly(21, 0), interval.BeginTime);
        Assert.Equal(new TimeOnly(23, 59), interval.EndTime);
    }

    [Fact]
    public void Resolve_без_индивидуального_расписания_берёт_глобальные_интервалы()
    {
        var global = new SoftwareUpdateSettings
        {
            RestrictUpdatesOutsideSchedule = true,
            SchedulerUpdateDownload = [Interval(1, 0, 2, 0)]
        };
        var schema = new UpdateScheduleSettings
        {
            IndividualSchedule = false,
            SchedulerUpdateDownload = [Interval(21, 0, 23, 59)]
        };

        var resolved = UpdateDownloadSchedule.Resolve(global, schema);

        Assert.True(resolved.RestrictOutsideSchedule);
        var interval = Assert.Single(resolved.Intervals);
        Assert.Equal(new TimeOnly(1, 0), interval.BeginTime);
        Assert.Equal(new TimeOnly(2, 0), interval.EndTime);
    }

    private static ScheduleTimeInterval Interval(int beginHour, int beginMinute, int endHour, int endMinute) =>
        new()
        {
            Id = 1,
            BeginTime = new TimeOnly(beginHour, beginMinute),
            EndTime = new TimeOnly(endHour, endMinute)
        };
}
