using Domain.Entitys.Interfaces;
using Domain.GisMt.Entity;

namespace Domain.GisMt;

/// <summary>
/// Статусы акта списания просроченных марок и их подписи для интерфейса.
/// </summary>
public static class GisMtReceiptStatus
{
    public const string Draft = "draft";
    public const string Sending = "sending";
    public const string Sent = "sent";
    public const string Error = "error";

    public static string Label(string status) => status switch
    {
        Sending => "Отправляется",
        Sent => "Отправлен",
        Error => "Ошибка",
        _ => "Черновик"
    };
}

/// <summary>
/// Строка акта списания: код марки и её товарные идентификаторы.
/// </summary>
public class GisMtReceiptLine
{
    public string Cis { get; set; } = string.Empty;

    public string SGtin { get; set; } = string.Empty;

    public string Gtin { get; set; } = string.Empty;

    /// <summary>
    /// Срок годности на момент подбора. В акте, сохранённом до появления поля, пусто:
    /// срок для него читается из остатков.
    /// </summary>
    public DateTime? ExpireDate { get; set; }
}

/// <summary>
/// Акт списания просроченных марок. Коды строк появляются при подборе и дальше не меняются.
/// </summary>
public class GisMtReceiptEntity : IHaveStringId
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string OrganisationInn { get; set; } = string.Empty;

    public string ProductGroup { get; set; } = string.Empty;

    public int ProductGroupId { get; set; }

    public string Kind { get; set; } = GisMtReceiptRules.ReceiptKind;

    public string Reason { get; set; } = GisMtReceiptRules.ExpirationReason;

    public string Status { get; set; } = GisMtReceiptStatus.Draft;

    public List<GisMtReceiptLine> Lines { get; set; } = [];

    public string GisMtDocumentId { get; set; } = string.Empty;

    /// <summary>
    /// Код статуса обработки документа в ГИС МТ: приходит из doc/info после отправки.
    /// </summary>
    public string GisMtStatus { get; set; } = string.Empty;

    /// <summary>
    /// Ошибки обработки акта в ГИС МТ из ответа doc/info.
    /// </summary>
    public string GisMtStatusText { get; set; } = string.Empty;

    public DateTime? GisMtStatusCheckedAt { get; set; }

    /// <summary>
    /// Марки возвращены в остаток после отказа ГИС МТ. До этого опрос повторяет возврат.
    /// </summary>
    public bool GisMtMarksReleased { get; set; }

    public string Error { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Когда строки акта последний раз сверены с остатками. У неотправленного черновика это дата
    /// последней обработки фоном: ею он и показывается в списке.
    /// </summary>
    public DateTime? UpdatedAt { get; set; }

    public string StatusLabel => GisMtReceiptStatus.Label(Status);

    public string GisMtStatusLabel => GisMtCrptStatus.Label(GisMtStatus);
}

/// <summary>
/// Правила акта списания: подбор просроченных марок, начало отправки, ошибка и успех.
/// </summary>
public static class GisMtReceiptRules
{
    public const string IntroducedStatus = "INTRODUCED";
    public const string ReceiptKind = "LK_RECEIPT";
    public const string ExpirationReason = "EXPIRATION";
    public const int MaxErrorLength = 300;

    /// <summary>
    /// Опрос статуса ГИС МТ: не чаще раза в минуту и не дольше недели после создания акта.
    /// </summary>
    public static readonly TimeSpan StatusCheckCooldown = TimeSpan.FromMinutes(1);

    public const int StatusCheckMaxAgeDays = 7;

    public const int StatusCheckLimit = 20;

    /// <summary>
    /// Потолок страниц опроса: защита от закладки, которая не двигается.
    /// </summary>
    public const int StatusCheckMaxPages = 50;

    /// <summary>
    /// Подбирает просроченные марки в акты: одна товарная группа на акт, не больше maxLines строк.
    /// В резерве только коды отправляемого акта: черновик пересобирается и свой код не держит.
    /// </summary>
    public static List<GisMtReceiptEntity> Take(
        IEnumerable<GisMtMarkEntity> marks,
        IEnumerable<string> reservedCises,
        DateTime utcNow,
        int maxLines)
    {
        var reserved = reservedCises.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var size = maxLines < 1 ? 10000 : maxLines;

        return marks
            .Where(mark => Takeable(mark, reserved, utcNow))
            .GroupBy(mark => mark.ProductGroup)
            .SelectMany(group => Chunk(group, utcNow, size))
            .ToList();
    }

    /// <summary>
    /// Переводит акт в отправку и возвращает идентификаторы марок, которые служба помечает проданными.
    /// </summary>
    public static List<string> BeginSend(GisMtReceiptEntity receipt)
    {
        receipt.Status = GisMtReceiptStatus.Sending;
        return receipt.Lines.Select(MarkId).ToList();
    }

    /// <summary>
    /// Идентификатор марки в остатках: sGTIN, если он есть, иначе КИ. У части товарных групп
    /// поля sgtin в ответе `cises/info` нет вовсе, и марка лежит под кодом идентификации.
    /// </summary>
    public static string MarkId(GisMtReceiptLine line) =>
        string.IsNullOrWhiteSpace(line.SGtin) ? line.Cis : line.SGtin;

    /// <summary>
    /// В Честный знак уходит только черновик: отправленный акт второй раз создал бы второй документ.
    /// </summary>
    public static bool CanSend(GisMtReceiptEntity receipt) =>
        receipt.Status == GisMtReceiptStatus.Draft;

    /// <summary>
    /// В черновик возвращают только акт с ошибкой: отправка не доведена до конца, и решать,
    /// повторять ли её, может человек. Отправленный и отправляемый акт не возвращаются.
    /// </summary>
    public static bool CanReturn(GisMtReceiptEntity receipt) =>
        receipt.Status == GisMtReceiptStatus.Error;

    /// <summary>
    /// Возвращает акт в черновик для повторной отправки. Текст прошлой ошибки снимается:
    /// в карточке он описывал бы уже другое состояние акта.
    /// </summary>
    public static void Return(GisMtReceiptEntity receipt)
    {
        receipt.Status = GisMtReceiptStatus.Draft;
        receipt.Error = string.Empty;
        ResetStatus(receipt);
    }

    /// <summary>
    /// Отправленный акт ждёт статуса ГИС МТ: номер документа есть, а статус ещё не окончательный.
    /// Ручная проверка из карточки не ждёт минутной паузы.
    /// </summary>
    public static bool NeedsStatusCheck(GisMtReceiptEntity receipt, DateTime utcNow, bool force = false) =>
        AwaitsGisMtStatus(receipt) && (force || StatusCheckDue(receipt.GisMtStatusCheckedAt, utcNow));

    /// <summary>
    /// Акт ждёт статуса ГИС МТ: отправлен, номер документа есть, статус ещё не окончательный.
    /// Минутная пауза здесь не учитывается: она остаётся в NeedsStatusCheck.
    /// </summary>
    public static bool AwaitsGisMtStatus(GisMtReceiptEntity receipt) =>
        receipt.Status == GisMtReceiptStatus.Sent
        && !string.IsNullOrEmpty(receipt.GisMtDocumentId)
        && !GisMtCrptStatus.IsFinal(receipt.GisMtStatus);

    /// <summary>
    /// ГИС МТ отказала в обработке, а марки ещё не вернулись в остаток: возврат повторяется,
    /// пока пометка «списана» не снимется со всех строк акта.
    /// </summary>
    public static bool NeedsMarksRelease(GisMtReceiptEntity receipt, DateTime utcNow, bool force = false)
    {
        if (receipt.Status != GisMtReceiptStatus.Sent
            || !GisMtCrptStatus.IsFailed(receipt.GisMtStatus)
            || receipt.GisMtMarksReleased)
            return false;

        return force || StatusCheckDue(receipt.GisMtStatusCheckedAt, utcNow);
    }

    /// <summary>
    /// Статус обработки пишется на акт. Ошибки обрезаются: карточка остаётся читаемой.
    /// </summary>
    public static void ApplyStatus(GisMtReceiptEntity receipt, GisMtReceiptStatusInfo info, DateTime utcNow)
    {
        receipt.GisMtStatus = info.Status;
        receipt.GisMtStatusText = Shorten(info.Text);
        receipt.GisMtStatusCheckedAt = utcNow;
        receipt.GisMtMarksReleased = false;
    }

    /// <summary>
    /// Новый документ в ГИС МТ или возврат в черновик снимают прошлый статус: он описывал бы другое состояние.
    /// </summary>
    public static void ResetStatus(GisMtReceiptEntity receipt)
    {
        receipt.GisMtStatus = string.Empty;
        receipt.GisMtStatusText = string.Empty;
        receipt.GisMtStatusCheckedAt = null;
        receipt.GisMtMarksReleased = false;
    }

    private static bool StatusCheckDue(DateTime? checkedAt, DateTime utcNow) =>
        checkedAt is null || checkedAt.Value <= utcNow - StatusCheckCooldown;

    /// <summary>
    /// Дописывают только отправляемый акт с номером документа: Честный знак его уже принял,
    /// повторной отправки нет — остаётся поставить статус и пометку «списана».
    /// </summary>
    public static bool CanFinish(GisMtReceiptEntity receipt) =>
        receipt.Status == GisMtReceiptStatus.Sending
        && !string.IsNullOrEmpty(receipt.GisMtDocumentId);

    /// <summary>
    /// Текст ошибки акта: длинное сообщение обрезается, чтобы карточка оставалась читаемой.
    /// </summary>
    public static string Shorten(string error) =>
        error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;

    public static void Fail(GisMtReceiptEntity receipt, string error)
    {
        receipt.Status = GisMtReceiptStatus.Error;
        receipt.Error = Shorten(error);
    }

    public static void Complete(GisMtReceiptEntity receipt, string gisMtDocumentId)
    {
        receipt.Status = GisMtReceiptStatus.Sent;
        receipt.GisMtDocumentId = gisMtDocumentId;
        ResetStatus(receipt);
    }

    private static bool Takeable(GisMtMarkEntity mark, HashSet<string> reserved, DateTime utcNow) =>
        !string.IsNullOrEmpty(mark.Cis)
        && mark.ExpireDate.HasValue
        && mark.ExpireDate.Value < utcNow
        && mark.Status == IntroducedStatus
        && !mark.Sold
        && !reserved.Contains(mark.Cis);

    private static IEnumerable<GisMtReceiptEntity> Chunk(
        IGrouping<string, GisMtMarkEntity> group,
        DateTime utcNow,
        int maxLines)
    {
        var marks = group.ToList();
        for (var skip = 0; skip < marks.Count; skip += maxLines)
        {
            var page = marks.Skip(skip).Take(maxLines).ToList();
            yield return Form(page, utcNow);
        }
    }

    private static GisMtReceiptEntity Form(List<GisMtMarkEntity> marks, DateTime utcNow) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        OrganisationInn = marks[0].OrganisationInn,
        ProductGroup = marks[0].ProductGroup,
        ProductGroupId = marks[0].ProductGroupId,
        Status = GisMtReceiptStatus.Draft,
        CreatedAt = utcNow,
        Lines = marks.Select(mark => new GisMtReceiptLine
        {
            Cis = mark.Cis,
            SGtin = mark.SGtin,
            Gtin = mark.Gtin,
            ExpireDate = mark.ExpireDate
        }).ToList()
    };
}
