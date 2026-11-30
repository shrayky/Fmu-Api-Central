using System.Text.Json;

namespace Domain.GisMt;

/// <summary>
/// Строка состава входящего УПД: наименование, GTIN, количество и коды маркировки.
/// </summary>
public sealed class GisMtDocumentProduct
{
    public string Name { get; init; } = string.Empty;

    public string Gtin { get; init; } = string.Empty;

    public string Quantity { get; init; } = string.Empty;

    public string Cis { get; init; } = string.Empty;
}

/// <summary>
/// Состав документа из сохранённого ответа doc/info. Массив products Честный знак кладёт
/// по-разному — внутри body или на верхнем уровне, — поэтому ищется первый массив с таким
/// именем на любой глубине. Не-JSON тело и отсутствие массива дают пустой состав: карточка
/// тогда показывает подпись, а не пустую таблицу.
/// </summary>
public static class GisMtDocumentProducts
{
    private const int MaxDepth = 6;

    public static List<GisMtDocumentProduct> Parse(string? body)
    {
        var products = new List<GisMtDocumentProduct>();

        if (string.IsNullOrWhiteSpace(body))
            return products;

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return products;
        }

        using (document)
        {
            if (!TryFindProducts(document.RootElement, 0, out var array))
                return products;

            foreach (var item in array.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                products.Add(new GisMtDocumentProduct
                {
                    Name = Read(item, "name"),
                    Gtin = Read(item, "gtin"),
                    Quantity = Read(item, "quantity"),
                    Cis = Read(item, "cis") is { Length: > 0 } cis ? cis : Read(item, "cisList")
                });
            }
        }

        return products;
    }

    private static bool TryFindProducts(JsonElement element, int depth, out JsonElement products)
    {
        products = default;

        if (depth > MaxDepth)
            return false;

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (TryFindProducts(item, depth + 1, out products))
                    return true;
            }

            return false;
        }

        if (element.ValueKind != JsonValueKind.Object)
            return false;

        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Array
                && string.Equals(property.Name, "products", StringComparison.OrdinalIgnoreCase))
            {
                products = property.Value;
                return true;
            }

            if (TryFindProducts(property.Value, depth + 1, out products))
                return true;
        }

        return false;
    }

    private static string Read(JsonElement item, string name)
    {
        foreach (var property in item.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;

            return Text(property.Value);
        }

        return string.Empty;
    }

    private static string Text(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.ToString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Array => string.Join(", ", value.EnumerateArray()
                .Select(Text)
                .Where(text => text.Length > 0)),
            _ => string.Empty
        };
}
