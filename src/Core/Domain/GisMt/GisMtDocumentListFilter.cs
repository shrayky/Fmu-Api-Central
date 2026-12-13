namespace Domain.GisMt;

/// <summary>
/// Коды отборов списка документов, которые не совпадают со статусами хранения.
/// </summary>
public static class GisMtDocumentListFilter
{
    /// <summary>
    /// Отправленные акты, у которых статус ГИС МТ ещё не окончательный.
    /// </summary>
    public const string AwaitingGisMt = "awaiting_gis";
}
