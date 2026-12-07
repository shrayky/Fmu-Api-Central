using System.Text.Json;
using Domain.Entitys.SettingsSchema;

namespace Domain.Tests;

public class GisMtProductMappingTests
{
    [Fact]
    public void Serialize_пишет_haveExpireDate()
    {
        var json = JsonSerializer.Serialize(new GisMtProductMapping { HaveExpireDate = true });

        Assert.Contains("\"haveExpireDate\":true", json);
        Assert.Contains("\"forbidSaleByExpireDate\":false", json);
    }

    [Fact]
    public void Радиоэлектроника_есть_в_справочнике_и_в_маппинге_Атол()
    {
        Assert.Equal("Радиоэлектронная продукция", TrueApiProductGroupCatalog.TitleByName("radio"));
        Assert.Equal("Радиоэлектронная продукция", TrueApiProductGroupCatalog.TitleByCode(28));
        Assert.Equal(28, TrueApiProductGroupCatalog.Resolve("radio").Code);

        Assert.Equal(
            "Радиоэлектронная продукция. Ноутбуки и смартфоны",
            TrueApiProductGroupCatalog.TitleByName("gadgets"));
        Assert.Equal(
            "Радиоэлектронная продукция. Ноутбуки и смартфоны",
            TrueApiProductGroupCatalog.TitleByCode(51));
        Assert.Equal(51, TrueApiProductGroupCatalog.Resolve("gadgets").Code);

        var radio = AtolToTrueApiGroupMap.Defaults[43];
        Assert.Equal(28, radio.TrueApiGroupId);
        Assert.Equal("Радиоэлектронная продукция", radio.Name);

        var gadgets = AtolToTrueApiGroupMap.Defaults[44];
        Assert.Equal(51, gadgets.TrueApiGroupId);
        Assert.Equal("Радиоэлектронная продукция. Ноутбуки и смартфоны", gadgets.Name);
    }

    [Theory]
    [InlineData("alcohol", 11, "Алкоголь")]
    [InlineData("titan", 31, "Титановая металлопродукция")]
    [InlineData("opticfiber", 34, "Оптоволокно и оптоволоконная продукция")]
    [InlineData("books", 36, "Печатная продукция")]
    [InlineData("fire", 40, "Средства обеспечения пожарной безопасности и пожаротушения")]
    [InlineData("heater", 41, "Отопительные приборы")]
    [InlineData("cableraw", 42, "Кабельно-проводниковая продукция")]
    [InlineData("polymer", 44, "Полимерные трубы")]
    [InlineData("carparts", 48, "Автозапчасти и комплектующие транспортных средств")]
    [InlineData("furslp", 49, "Натуральный мех")]
    [InlineData("nicotindev", 50, "Радиоэлектронная продукция. Электронные системы доставки никотина")]
    [InlineData("frozen", 52, "Полуфабрикаты и замороженные продукты")]
    [InlineData("fertilizers", 53, "Удобрения в потребительской упаковке")]
    [InlineData("homeware", 54, "Товары для дома и интерьера")]
    [InlineData("pyrotechnics", 59, "Пиротехнические изделия")]
    public void Недостающая_группа_ЧЗ_резолвится_по_имени_API(string name, int code, string title)
    {
        Assert.Equal(title, TrueApiProductGroupCatalog.TitleByName(name));
        Assert.Equal(title, TrueApiProductGroupCatalog.TitleByCode(code));
        Assert.Equal(code, TrueApiProductGroupCatalog.Resolve(name).Code);
    }

    [Fact]
    public void CopyDefaults_копирует_HaveExpireDate()
    {
        var original = AtolToTrueApiGroupMap.Defaults[13];
        var previousExpire = original.HaveExpireDate;
        var previousForbid = original.ForbidSaleByExpireDate;
        original.HaveExpireDate = true;
        original.ForbidSaleByExpireDate = true;

        try
        {
            var copy = AtolToTrueApiGroupMap.CopyDefaults()
                .Single(item => item.AtolCode == 13);

            Assert.True(copy.HaveExpireDate);
            Assert.True(copy.ForbidSaleByExpireDate);
        }
        finally
        {
            original.HaveExpireDate = previousExpire;
            original.ForbidSaleByExpireDate = previousForbid;
        }
    }
}
