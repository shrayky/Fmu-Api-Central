using Domain.GisMt;

namespace Domain.Tests;

public class GisMtDocumentPartiesTests
{
    /// <summary>
    /// Стороны УПД лежат в body: поставщик в sellerInfo, адрес доставки — адрес покупателя.
    /// </summary>
    [Fact]
    public void Parse_читает_поставщика_и_адрес_доставки()
    {
        const string body = """
            [
                {
                    "number": "ON_1",
                    "receiverName": "ИП БОЛЬШАКОВ СЕРГЕЙ АЛЕКСАНДРОВИЧ",
                    "body": {
                        "sumNds": "5782.00",
                        "function": "СЧФДОП",
                        "sellerInfo": {
                            "name": "АО \"ИСКРА\"",
                            "inn": "2439001597",
                            "kpp": "243901001",
                            "address": "662255 Ужурский р-н Ужур г. Ленина ул. д. № 82Б"
                        },
                        "buyerInfo": {
                            "name": "Большаков Сергей Александрович",
                            "address": "660122, Красноярский край, Красноярск г, д.101, 31 КВ"
                        }
                    }
                }
            ]
            """;

        var parties = GisMtDocumentParties.Parse(body);

        Assert.Equal("АО \"ИСКРА\"", parties.SellerName);
        Assert.Equal("2439001597", parties.SellerInn);
        Assert.Equal("243901001", parties.SellerKpp);
        Assert.Equal("660122, Красноярский край, Красноярск г, д.101, 31 КВ", parties.DeliveryAddress);
    }

    /// <summary>
    /// sellerInfo и buyerInfo встречаются и на верхнем уровне: вложенность ответов разная.
    /// </summary>
    [Fact]
    public void Parse_читает_верхний_уровень()
    {
        const string body = """
            {
                "sellerInfo": { "name": "АО \"ИСКРА\"", "inn": "2439001597", "kpp": "243901001" },
                "buyerInfo": { "address": "660122, Красноярск г, д.101" }
            }
            """;

        var parties = GisMtDocumentParties.Parse(body);

        Assert.Equal("АО \"ИСКРА\"", parties.SellerName);
        Assert.Equal("660122, Красноярск г, д.101", parties.DeliveryAddress);
    }

    /// <summary>
    /// Пустое, не-JSON тело и ответ без сторон дают пустые поля, а не исключение.
    /// </summary>
    [Fact]
    public void Parse_пустые_стороны_вместо_ошибки()
    {
        foreach (var body in new[] { null, "", "not-json", """{"body":{}}""" })
        {
            var parties = GisMtDocumentParties.Parse(body);

            Assert.Equal(string.Empty, parties.SellerName);
            Assert.Equal(string.Empty, parties.SellerInn);
            Assert.Equal(string.Empty, parties.SellerKpp);
            Assert.Equal(string.Empty, parties.DeliveryAddress);
        }
    }
}
