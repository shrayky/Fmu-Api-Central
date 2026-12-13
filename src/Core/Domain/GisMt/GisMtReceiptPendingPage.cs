namespace Domain.GisMt;

/// <summary>
/// Страница отправленных актов для опроса статусов: строки и закладка продолжения.
/// </summary>
public sealed class GisMtReceiptPendingPage
{
    public List<GisMtReceiptEntity> Rows { get; init; } = [];

    public string Bookmark { get; init; } = string.Empty;
}
