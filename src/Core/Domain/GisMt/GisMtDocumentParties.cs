using System.Text.Json;

namespace Domain.GisMt;

/// <summary>
/// Стороны УПД из сохранённого ответа doc/info: поставщик и адрес доставки.
/// sellerInfo и buyerInfo в ответе лежат с разной вложенностью, поэтому объекты ищутся
/// по имени на любой глубине, как состав документа.
/// </summary>
public sealed class GisMtDocumentParties
{
    private const int MaxDepth = 6;

    public string SellerName { get; init; } = string.Empty;

    public string SellerInn { get; init; } = string.Empty;

    public string SellerKpp { get; init; } = string.Empty;

    /// <summary>
    /// Доставка идёт на адрес покупателя: отдельного поля адреса доставки в ответе doc/info нет.
    /// </summary>
    public string DeliveryAddress { get; init; } = string.Empty;

    public static GisMtDocumentParties Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return new GisMtDocumentParties();

        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return new GisMtDocumentParties();
        }

        using (document)
        {
            var seller = Find(document.RootElement, "sellerInfo", 0);
            var buyer = Find(document.RootElement, "buyerInfo", 0);

            return new GisMtDocumentParties
            {
                SellerName = Read(seller, "name"),
                SellerInn = Read(seller, "inn"),
                SellerKpp = Read(seller, "kpp"),
                DeliveryAddress = Read(buyer, "address")
            };
        }
    }

    private static JsonElement? Find(JsonElement element, string name, int depth)
    {
        if (depth > MaxDepth)
            return null;

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var found = Find(item, name, depth + 1);
                if (found is not null)
                    return found;
            }

            return null;
        }

        if (element.ValueKind != JsonValueKind.Object)
            return null;

        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object
                && string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }

            var nested = Find(property.Value, name, depth + 1);
            if (nested is not null)
                return nested;
        }

        return null;
    }

    private static string Read(JsonElement? item, string name)
    {
        if (item is null || item.Value.ValueKind != JsonValueKind.Object)
            return string.Empty;

        foreach (var property in item.Value.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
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
            _ => string.Empty
        };
}
