using Domain.GisMt;

namespace Domain.Tests;

public class GisMtJobStatusTextTests
{
    private static readonly DateTimeOffset Started = new(2026, 11, 27, 12, 47, 0, TimeSpan.FromHours(7));

    private static readonly DateTimeOffset At = new(2026, 11, 27, 12, 50, 0, TimeSpan.FromHours(7));

    [Fact]
    public void Выполнение_называет_время_старта_и_последний_шаг()
    {
        Assert.Equal(
            "Выполняется с 12:47.",
            GisMtJobStatusText.Format(GisMtJobPhase.Running, At, Started, "", ""));
        Assert.Equal(
            "Выполняется с 12:47: отправлен акт 1 из 2.",
            GisMtJobStatusText.Format(GisMtJobPhase.Running, At, Started, " отправлен акт 1 из 2 ", ""));
    }

    [Fact]
    public void Успешный_проход_показывает_что_сделано()
    {
        Assert.Equal(
            "Успешно.",
            GisMtJobStatusText.Format(GisMtJobPhase.Success, At, null, "", ""));
        Assert.Equal(
            "Успешно: документов 3, марок 40.",
            GisMtJobStatusText.Format(GisMtJobPhase.Success, At, null, "документов 3, марок 40", ""));
    }

    [Fact]
    public void Ошибка_оставляет_текст_отказа_и_итог_запуска()
    {
        Assert.Equal(
            "Ошибка: нет связи.",
            GisMtJobStatusText.Format(GisMtJobPhase.Failed, At, null, "", " нет связи "));
        Assert.Equal(
            "Ошибка: нет связи. За этот запуск: актов 1, марок 20.",
            GisMtJobStatusText.Format(GisMtJobPhase.Failed, At, null, "актов 1, марок 20", "нет связи"));
        Assert.Equal(
            "Ошибка: сбой задания.",
            GisMtJobStatusText.Format(GisMtJobPhase.Failed, At, null, "", " "));
    }

    [Fact]
    public void Без_токена_задача_ждёт_его_а_не_молчит()
    {
        Assert.Equal(
            "Ожидает токен True API.",
            GisMtJobStatusText.Format(GisMtJobPhase.NoToken, At, null, "", ""));
    }

    [Fact]
    public void Итог_называется_для_каждого_вида_работ()
    {
        var documents = new GisMtSyncReport { DocumentsLoaded = 3, MarksSaved = 40 };
        var stock = new GisMtSyncReport { MarksSaved = 1200 };
        var statuses = new GisMtSyncReport { StatusesChecked = 2 };
        var writeOff = new GisMtSyncReport
        {
            MarksExpired = 340,
            MarksGone = 10,
            MarksPackages = 4,
            MarksSending = 6,
            ReceiptsCreated = 2,
            MarksAdded = 200,
            ReceiptsSent = 1
        };

        Assert.Equal("документов 3, марок 40", GisMtJobStatusText.Summary(GisMtJobKinds.Documents, documents));
        Assert.Equal("марок 1200", GisMtJobStatusText.Summary(GisMtJobKinds.Stock, stock));
        Assert.Equal(
            "марок 1200, не в загрузке 35, статус сменён 35",
            GisMtJobStatusText.Summary(
                GisMtJobKinds.Stock,
                new GisMtSyncReport { MarksSaved = 1200, MarksMissedChecked = 35, MarksStatusChanged = 35 }));
        Assert.Equal(
            "марок 1200, списанных в обороте 50, пометка снята 12",
            GisMtJobStatusText.Summary(
                GisMtJobKinds.Stock,
                new GisMtSyncReport { MarksSaved = 1200, MarksSoldChecked = 50, MarksSoldCleared = 12 }));
        Assert.Equal(
            "марок 3, списанных в обороте 4, пометка снята 0",
            GisMtJobStatusText.Summary(
                GisMtJobKinds.Stock,
                new GisMtSyncReport { MarksSaved = 3, MarksSoldChecked = 4, MarksSoldCleared = 0 }));
        Assert.Equal("проверено 2", GisMtJobStatusText.Summary(GisMtJobKinds.ReceiptStatuses, statuses));
        Assert.Equal(
            "просрочено 340, вне оборота 10, упаковок 4, отправляется 6, в черновиках 200, актов 2, отправлено актов 1",
            GisMtJobStatusText.Summary(GisMtJobKinds.WriteOff, writeOff));
        Assert.Equal("", GisMtJobStatusText.Summary(GisMtJobKinds.ProductGroups, new GisMtSyncReport()));
    }

    /// <summary>
    /// Итог опроса статусов: сколько актов ждёт, сколько проверено и сколько финальных пропущено.
    /// Нулевые ожидающие и финальные не шумят, «ожидающих нет» — отдельный случай.
    /// </summary>
    [Fact]
    public void Итог_опросов_статусов_различает_ожидающих_проверенных_и_финальных()
    {
        Assert.Equal(
            "ожидают 15, проверено 5, пропущено финальных 20",
            GisMtJobStatusText.Summary(GisMtJobKinds.ReceiptStatuses, new GisMtSyncReport
            {
                StatusesAwaiting = 15,
                StatusesChecked = 5,
                StatusesSkippedFinal = 20
            }));

        Assert.Equal(
            "ожидают 15, проверено 0",
            GisMtJobStatusText.Summary(
                GisMtJobKinds.ReceiptStatuses,
                new GisMtSyncReport { StatusesAwaiting = 15 }));

        Assert.Equal(
            "пропущено финальных 20, проверено 0",
            GisMtJobStatusText.Summary(
                GisMtJobKinds.ReceiptStatuses,
                new GisMtSyncReport { StatusesSkippedFinal = 20 }));

        Assert.Equal(
            "проверено 5",
            GisMtJobStatusText.Summary(
                GisMtJobKinds.ReceiptStatuses,
                new GisMtSyncReport { StatusesChecked = 5 }));

        Assert.Equal(
            "ожидающих нет",
            GisMtJobStatusText.Summary(GisMtJobKinds.ReceiptStatuses, new GisMtSyncReport()));
    }

    [Fact]
    public void Списание_без_просроченных_и_выключенное_списание_не_выглядят_одинаково()
    {
        Assert.Equal(
            "просроченных нет",
            GisMtJobStatusText.Summary(GisMtJobKinds.WriteOff, new GisMtSyncReport()));

        Assert.Equal(
            "автосписание выключено",
            GisMtJobStatusText.Summary(
                GisMtJobKinds.WriteOff,
                new GisMtSyncReport { Note = "автосписание выключено" }));
    }

    [Fact]
    public void Виды_работ_идут_в_порядке_таблицы_и_имеют_подписи()
    {
        Assert.Equal(
            ["productGroups", "documents", "stock", "writeOff", "receiptStatuses"],
            GisMtJobKinds.All);
        Assert.Equal("Товарные группы", GisMtJobKinds.Title(GisMtJobKinds.ProductGroups));
        Assert.Equal("Списание", GisMtJobKinds.Title(GisMtJobKinds.WriteOff));
        Assert.Equal("Статусы актов", GisMtJobKinds.Title(GisMtJobKinds.ReceiptStatuses));
    }
}
