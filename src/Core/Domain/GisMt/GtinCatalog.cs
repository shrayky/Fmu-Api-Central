using System.Text.Json.Serialization;
using Domain.Entitys.Interfaces;
using Domain.Entitys.SettingsSchema;

namespace Domain.GisMt;

/// <summary>
/// Строка общего каталога GTIN: код, название товара и его товарная группа.
/// </summary>
public sealed class GtinCatalogEntity : IHaveStringId
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("gtin")]
    public string Gtin { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("productGroup")]
    public string ProductGroup { get; set; } = string.Empty;

    [JsonPropertyName("productGroupId")]
    public int ProductGroupId { get; set; }

    /// <summary>
    /// Название группы для показа: в каталоге хранится имя API, в отборах и таблице — русское.
    /// </summary>
    [JsonPropertyName("productGroupName")]
    public string ProductGroupName => TrueApiProductGroupCatalog.TitleByName(ProductGroup);
}

/// <summary>
/// Правило каталога: уже сохранённый GTIN не перезаписывается, новое имя не затирается пустым.
/// </summary>
public static class GtinCatalog
{
    public static List<GtinCatalogEntity> Missing(
        IEnumerable<string> knownGtins,
        IEnumerable<GtinCatalogEntity> incoming)
    {
        var known = knownGtins.ToHashSet(StringComparer.Ordinal);
        var rows = new List<GtinCatalogEntity>();
        var byGtin = new Dictionary<string, GtinCatalogEntity>(StringComparer.Ordinal);

        foreach (var row in incoming)
        {
            var gtin = (row.Gtin ?? "").Trim();
            if (gtin.Length == 0 || known.Contains(gtin))
                continue;

            if (!byGtin.TryGetValue(gtin, out var saved))
            {
                saved = new GtinCatalogEntity { Id = gtin, Gtin = gtin };
                byGtin.Add(gtin, saved);
                rows.Add(saved);
            }

            if (string.IsNullOrWhiteSpace(saved.Name) && !string.IsNullOrWhiteSpace(row.Name))
                saved.Name = row.Name.Trim();

            if (string.IsNullOrEmpty(saved.ProductGroup) && !string.IsNullOrEmpty(row.ProductGroup))
            {
                saved.ProductGroup = row.ProductGroup;
                saved.ProductGroupId = row.ProductGroupId;
            }
        }

        return rows;
    }
}
