using Domain.GisMt;

namespace Domain.Tests;

public class GisMtReceiptStatusTests
{
    private static readonly DateTime UtcNow = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("IN_PROGRESS", "Проверяется")]
    [InlineData("CHECKED_OK", "Обработан")]
    [InlineData("CHECKED_NOT_OK", "Обработан с ошибками")]
    [InlineData("PARSE_ERROR", "Обработан с ошибками")]
    [InlineData("PROCESSING_ERROR", "Техническая ошибка")]
    [InlineData("ACCEPTED", "Принят")]
    [InlineData("WAIT_ACCEPTANCE", "Ожидает приёмку")]
    [InlineData("", "")]
    [InlineData("SOMETHING", "SOMETHING")]
    public void Подпись_статуса_ГИС_МТ(string status, string label)
    {
        Assert.Equal(label, GisMtCrptStatus.Label(status));
    }

    /// <summary>
    /// Отбор ждущих статус не учитывает минутную паузу: пауза остаётся в NeedsStatusCheck.
    /// </summary>
    [Fact]
    public void Ждущий_статуса_акт_отбирается_без_учёта_паузы()
    {
        var inProgress = Receipt(GisMtReceiptStatus.Sent, GisMtCrptStatus.InProgress);
        inProgress.GisMtStatusCheckedAt = UtcNow;

        Assert.True(GisMtReceiptRules.AwaitsGisMtStatus(inProgress));
        Assert.True(GisMtReceiptRules.AwaitsGisMtStatus(Receipt(GisMtReceiptStatus.Sent, string.Empty)));

        var final = Receipt(GisMtReceiptStatus.Sent, GisMtCrptStatus.CheckedOk);
        Assert.False(GisMtReceiptRules.AwaitsGisMtStatus(final));

        var draft = Receipt(GisMtReceiptStatus.Draft, string.Empty);
        Assert.False(GisMtReceiptRules.AwaitsGisMtStatus(draft));

        var noDocument = Receipt(GisMtReceiptStatus.Sent, string.Empty);
        noDocument.GisMtDocumentId = string.Empty;
        Assert.False(GisMtReceiptRules.AwaitsGisMtStatus(noDocument));
    }

    [Fact]
    public void Фильтр_документов_ожидающих_статус_имеет_код()
    {
        Assert.Equal("awaiting_gis", GisMtDocumentListFilter.AwaitingGisMt);
    }

    [Theory]
    [InlineData("CHECKED_OK", true, false)]
    [InlineData("CHECKED_NOT_OK", true, true)]
    [InlineData("PARSE_ERROR", true, true)]
    [InlineData("PROCESSING_ERROR", true, true)]
    [InlineData("ACCEPTED", true, false)]
    [InlineData("IN_PROGRESS", false, false)]
    [InlineData("WAIT_ACCEPTANCE", false, false)]
    [InlineData("", false, false)]
    public void Окончательный_и_отказный_статус(string status, bool final, bool failed)
    {
        Assert.Equal(final, GisMtCrptStatus.IsFinal(status));
        Assert.Equal(failed, GisMtCrptStatus.IsFailed(status));
    }

    /// <summary>
    /// Отправленный акт опрашивается, пока статус не окончательный; минутная пауза не даёт
    /// ходить в Честный знак на каждом круге воркера.
    /// </summary>
    [Fact]
    public void Опрос_ждёт_окончательного_статуса_и_соблюдает_паузу()
    {
        var receipt = Receipt(GisMtReceiptStatus.Sent, GisMtCrptStatus.InProgress);

        Assert.True(GisMtReceiptRules.NeedsStatusCheck(receipt, UtcNow));

        receipt.GisMtStatusCheckedAt = UtcNow.AddSeconds(-30);
        Assert.False(GisMtReceiptRules.NeedsStatusCheck(receipt, UtcNow));
        Assert.True(GisMtReceiptRules.NeedsStatusCheck(receipt, UtcNow, force: true));

        receipt.GisMtStatusCheckedAt = UtcNow.AddMinutes(-2);
        Assert.True(GisMtReceiptRules.NeedsStatusCheck(receipt, UtcNow));
    }

    [Fact]
    public void Окончательный_статус_не_опрашивается()
    {
        var receipt = Receipt(GisMtReceiptStatus.Sent, GisMtCrptStatus.CheckedOk);

        Assert.False(GisMtReceiptRules.NeedsStatusCheck(receipt, UtcNow));
        Assert.False(GisMtReceiptRules.NeedsMarksRelease(receipt, UtcNow));
    }

    [Fact]
    public void Черновик_и_акт_без_документа_не_опрашиваются()
    {
        var draft = Receipt(GisMtReceiptStatus.Draft, string.Empty);
        var sentWithoutDocument = Receipt(GisMtReceiptStatus.Sent, string.Empty);
        sentWithoutDocument.GisMtDocumentId = string.Empty;

        Assert.False(GisMtReceiptRules.NeedsStatusCheck(draft, UtcNow));
        Assert.False(GisMtReceiptRules.NeedsStatusCheck(sentWithoutDocument, UtcNow));
    }

    /// <summary>
    /// После отказа марки возвращаются, пока пометка не снимется со всех строк; флаг переживает паузу.
    /// </summary>
    [Fact]
    public void Отказ_требует_возврата_марок_до_флага()
    {
        var receipt = Receipt(GisMtReceiptStatus.Sent, GisMtCrptStatus.CheckedNotOk);
        receipt.GisMtStatusCheckedAt = UtcNow;

        Assert.True(GisMtReceiptRules.NeedsMarksRelease(receipt, UtcNow.AddMinutes(2)));
        Assert.False(GisMtReceiptRules.NeedsMarksRelease(receipt, UtcNow.AddSeconds(30)));

        receipt.GisMtMarksReleased = true;
        Assert.False(GisMtReceiptRules.NeedsMarksRelease(receipt, UtcNow.AddMinutes(2)));
    }

    [Fact]
    public void Новый_документ_сбрасывает_прошлый_статус()
    {
        var receipt = Receipt(GisMtReceiptStatus.Sending, GisMtCrptStatus.CheckedNotOk);
        receipt.GisMtStatusText = "код не найден";
        receipt.GisMtStatusCheckedAt = UtcNow;
        receipt.GisMtMarksReleased = true;

        GisMtReceiptRules.Complete(receipt, "doc-1");

        Assert.Equal(string.Empty, receipt.GisMtStatus);
        Assert.Equal(string.Empty, receipt.GisMtStatusText);
        Assert.Null(receipt.GisMtStatusCheckedAt);
        Assert.False(receipt.GisMtMarksReleased);
    }

    [Fact]
    public void Возврат_в_черновик_сбрасывает_прошлый_статус()
    {
        var receipt = Receipt(GisMtReceiptStatus.Error, GisMtCrptStatus.CheckedNotOk);
        receipt.GisMtStatusText = "код не найден";
        receipt.GisMtStatusCheckedAt = UtcNow;
        receipt.GisMtMarksReleased = true;

        GisMtReceiptRules.Return(receipt);

        Assert.Equal(string.Empty, receipt.GisMtStatus);
        Assert.Equal(string.Empty, receipt.GisMtStatusText);
        Assert.Null(receipt.GisMtStatusCheckedAt);
        Assert.False(receipt.GisMtMarksReleased);
    }

    private static GisMtReceiptEntity Receipt(string status, string gisMtStatus) => new()
    {
        Id = "r1",
        Status = status,
        GisMtDocumentId = status == GisMtReceiptStatus.Sent ? "doc-1" : string.Empty,
        GisMtStatus = gisMtStatus
    };
}
