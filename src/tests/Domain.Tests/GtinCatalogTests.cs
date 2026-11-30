using System.Text.Json;
using Domain.Entitys.SettingsSchema;
using Domain.GisMt;

namespace Domain.Tests;

public class GtinCatalogTests
{
    [Fact]
    public void В_каталог_попадает_только_код_которого_нет()
    {
        var known = new[] { "0461" };
        var incoming = new[]
        {
            new GtinCatalogEntity { Gtin = "0461", Name = "Другое имя", ProductGroup = "milk", ProductGroupId = 8 },
            new GtinCatalogEntity { Gtin = "", Name = "Без кода", ProductGroup = "milk", ProductGroupId = 8 },
            new GtinCatalogEntity { Gtin = "0462", Name = "Молоко", ProductGroup = "milk", ProductGroupId = 8 },
            new GtinCatalogEntity { Gtin = "0462", Name = "Молоко 2", ProductGroup = "water", ProductGroupId = 12 }
        };

        var missing = GtinCatalog.Missing(known, incoming);

        var row = Assert.Single(missing);
        Assert.Equal("0462", row.Id);
        Assert.Equal("0462", row.Gtin);
        Assert.Equal("Молоко", row.Name);
        Assert.Equal("milk", row.ProductGroup);
        Assert.Equal(8, row.ProductGroupId);
    }

    [Fact]
    public void Пустое_имя_не_затирает_найденное_позже()
    {
        var incoming = new[]
        {
            new GtinCatalogEntity { Gtin = "0463", Name = "", ProductGroup = "milk", ProductGroupId = 8 },
            new GtinCatalogEntity { Gtin = "0463", Name = "Кефир", ProductGroup = "milk", ProductGroupId = 8 }
        };

        var missing = GtinCatalog.Missing([], incoming);

        Assert.Equal("Кефир", Assert.Single(missing).Name);
    }

    [Fact]
    public void Название_товарной_группы_в_строке_каталога_на_русском()
    {
        var row = new GtinCatalogEntity { Gtin = "0461", Name = "Вода", ProductGroup = "water" };

        Assert.Equal("Вода", row.ProductGroupName);
        Assert.Equal("Вода", TrueApiProductGroupCatalog.TitleByName(" water "));
    }

    [Fact]
    public void Неизвестная_товарная_группа_показывается_как_в_API()
    {
        var row = new GtinCatalogEntity { ProductGroup = "unknown-group" };

        Assert.Equal("unknown-group", row.ProductGroupName);
        Assert.Equal("", new GtinCatalogEntity().ProductGroupName);
    }

    [Fact]
    public void Строка_каталога_отдаёт_название_группы_полем_productGroupName()
    {
        var json = JsonSerializer.Serialize(new GtinCatalogEntity
        {
            Gtin = "0461",
            ProductGroup = "softdrinks",
            ProductGroupId = 23
        });

        using var document = JsonDocument.Parse(json);
        Assert.Equal(
            "Безалкогольные напитки",
            document.RootElement.GetProperty("productGroupName").GetString());
    }
}
