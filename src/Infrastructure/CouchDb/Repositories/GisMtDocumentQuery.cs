namespace CouchDb.Repositories;

/// <summary>
/// Страница входящих документов. Равенства organisationInn и status стоят в sort перед data.loadedAt.
/// При курсоре граница $lte: строгий $lt прячет остальные документы прохода с тем же LoadedAt.
/// Номер сравнивается в памяти, это не второй диапазон запроса.
/// </summary>
public static class GisMtDocumentQuery
{
    public static Dictionary<string, object> Search(
        string organisationInn,
        string status,
        DateTime? before,
        int pageSize)
    {
        var selector = new Dictionary<string, object>();
        var sort = new List<Dictionary<string, string>>();
        MangoSort.Text(selector, sort, "data.organisationInn", organisationInn, "desc");
        MangoSort.Text(selector, sort, "data.status", status, "desc");

        return MangoSort.Page(
            selector,
            sort,
            "data.loadedAt",
            before.HasValue
                ? new Dictionary<string, object> { ["$lte"] = before.Value }
                : MangoSort.GreaterThanNull(),
            "desc",
            0,
            pageSize);
    }
}
