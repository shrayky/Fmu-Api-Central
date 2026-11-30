using Application.GisMt.Services;
using Domain.GisMt;

namespace Application.Tests;

public class GisMtJobStatusTests
{
    private static readonly DateTimeOffset Started = new(2026, 11, 27, 12, 47, 0, TimeSpan.FromHours(7));

    private static readonly DateTimeOffset At = new(2026, 11, 27, 12, 50, 0, TimeSpan.FromHours(7));

    private static readonly DateTimeOffset Next = new(2026, 11, 27, 13, 50, 0, TimeSpan.FromHours(7));

    [Fact]
    public void Начатый_проход_виден_как_выполняющийся()
    {
        var sut = new GisMtJobStatus();

        sut.Begin("1234567890", GisMtJobKinds.WriteOff, Started, Next);

        var line = Assert.Single(sut.Current("1234567890"));
        Assert.Equal(GisMtJobPhase.Running, line.Phase);
        Assert.True(line.IsRunning);
        Assert.Equal("Выполняется с 12:47.", line.State);
        Assert.Equal(Started, line.StartedAt);
        Assert.Equal(Next, line.NextAt);
        Assert.Equal("Списание", line.Title);
    }

    [Fact]
    public void Шаг_прохода_дописывается_к_состоянию_и_не_меняет_старт()
    {
        var sut = new GisMtJobStatus();
        sut.Begin("1234567890", GisMtJobKinds.WriteOff, Started, Next);

        sut.Progress("1234567890", GisMtJobKinds.WriteOff, At, "отправлен акт 1 из 2");

        var line = Assert.Single(sut.Current("1234567890"));
        Assert.Equal("Выполняется с 12:47: отправлен акт 1 из 2.", line.State);
        Assert.Equal(Started, line.StartedAt);
        Assert.Equal(At, line.At);
        Assert.Equal("отправлен акт 1 из 2", line.Note);
    }

    [Fact]
    public void Законченный_проход_показывает_итог_и_перестаёт_быть_выполняющимся()
    {
        var sut = new GisMtJobStatus();
        sut.Begin("1234567890", GisMtJobKinds.Documents, Started, Next);

        sut.Finish(
            "1234567890",
            GisMtJobKinds.Documents,
            At,
            GisMtJobStatusText.Summary(
                GisMtJobKinds.Documents,
                new GisMtSyncReport { DocumentsLoaded = 2, MarksSaved = 5 }),
            string.Empty,
            Next);

        var line = Assert.Single(sut.Current("1234567890"));
        Assert.Equal(GisMtJobPhase.Success, line.Phase);
        Assert.False(line.IsRunning);
        Assert.True(line.IsSuccess);
        Assert.Equal("Успешно: документов 2, марок 5.", line.State);
        Assert.Null(line.StartedAt);
    }

    [Fact]
    public void Отказ_прохода_показывает_причину_и_что_успели_сделать()
    {
        var sut = new GisMtJobStatus();

        sut.Finish("1234567890", GisMtJobKinds.WriteOff, At, "актов 1", "Нет связи с True API", Next);

        var line = Assert.Single(sut.Current("1234567890"));
        Assert.Equal(GisMtJobPhase.Failed, line.Phase);
        Assert.False(line.IsSuccess);
        Assert.Equal("Ошибка: Нет связи с True API. За этот запуск: актов 1.", line.State);
    }

    [Fact]
    public void Организация_без_токена_видна_отдельным_состоянием()
    {
        var sut = new GisMtJobStatus();

        sut.NoToken("1234567890", GisMtJobKinds.Stock, At, Next);

        var line = Assert.Single(sut.Current("1234567890"));
        Assert.Equal(GisMtJobPhase.NoToken, line.Phase);
        Assert.Equal("Ожидает токен True API.", line.State);
        Assert.Equal("Остатки", line.Title);
    }

    [Fact]
    public void Строки_различаются_по_организации_и_виду_работ_и_идут_в_порядке_таблицы()
    {
        var sut = new GisMtJobStatus();

        sut.Finish("2222222222", GisMtJobKinds.Stock, At, "марок 3", "", Next);
        sut.Finish("1111111111", GisMtJobKinds.WriteOff, At, "актов 1", "", Next);
        sut.Finish("1111111111", GisMtJobKinds.ProductGroups, At, "", "", Next);

        Assert.Equal(
            ["1111111111/productGroups", "1111111111/writeOff", "2222222222/stock"],
            sut.Current().Select(line => $"{line.Inn}/{line.Kind}"));
        Assert.Equal(
            ["1111111111/productGroups", "1111111111/writeOff"],
            sut.Current("1111111111").Select(line => $"{line.Inn}/{line.Kind}"));
    }

    [Fact]
    public void Следующий_проход_того_же_вида_заменяет_итог_прошлого()
    {
        var sut = new GisMtJobStatus();
        sut.Finish("1234567890", GisMtJobKinds.WriteOff, At, "актов 1", "", Next);

        sut.Begin("1234567890", GisMtJobKinds.WriteOff, Next, Next.AddMinutes(1));

        var line = Assert.Single(sut.Current("1234567890"));
        Assert.Equal("Выполняется с 13:50.", line.State);
        Assert.Equal(string.Empty, line.Note);
        Assert.Equal(Next.AddMinutes(1), line.NextAt);
    }
}
