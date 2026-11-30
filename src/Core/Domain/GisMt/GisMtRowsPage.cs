namespace Domain.GisMt;

/// <summary>
/// Страница журнала или таблицы раздела «ГИС МТ»: сколько строк пропущено и есть ли ещё.
/// </summary>
public sealed class GisMtRowsPage<T>
{
    public List<T> Rows { get; set; } = [];

    public int Skip { get; set; }

    /// <summary>
    /// Закладка _find. Пустая — страница с начала. Skip для остатков не используется:
    /// с ним CouchDB заново читает уже показанные строки.
    /// </summary>
    public string Bookmark { get; set; } = "";

    public bool HasMore { get; set; }
}
