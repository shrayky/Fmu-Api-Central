using Domain.GisMt;

namespace Domain.Tests;

public class GisMtDocumentProductsTests
{
    /// <summary>
    /// Состав приходит в теле ответа doc/info: массив товаров ищется по имени на любой глубине.
    /// </summary>
    [Fact]
    public void Parse_находит_товары_внутри_body()
    {
        const string body = """
            {
                "body": {
                    "products": [
                        {
                            "name": "Пармезан классический выдержанный сыр 45% АЛЬПЕДРИ брус 4 кг*4",
                            "article": "ЦЮ014554",
                            "codeType": "OSU",
                            "gtin": "04811208001623",
                            "quantity": "1",
                            "strNum": 2
                        },
                        {
                            "name": "Сыр \"Пружанский\" со вкусом сливок",
                            "article": "ЦЮ015966",
                            "codeType": "OSU",
                            "gtin": "04810701019661",
                            "quantity": "3",
                            "strNum": 3
                        }
                    ],
                    "productsTotal": 2
                },
                "content": "<?xml version=\"1.0\" encoding=\"windows-1251\"?><Файл/>",
                "errors": []
            }
            """;

        var products = GisMtDocumentProducts.Parse(body);

        Assert.Equal(2, products.Count);
        Assert.Equal("Пармезан классический выдержанный сыр 45% АЛЬПЕДРИ брус 4 кг*4", products[0].Name);
        Assert.Equal("04811208001623", products[0].Gtin);
        Assert.Equal("1", products[0].Quantity);
        Assert.Equal(string.Empty, products[0].Cis);
        Assert.Equal("04810701019661", products[1].Gtin);
    }

    /// <summary>
    /// Массив может лежать и на верхнем уровне, а количество прийти числом.
    /// </summary>
    [Fact]
    public void Parse_читает_верхний_уровень_и_числовое_количество()
    {
        const string body = """{"products":[{"name":"Сыр","gtin":"04610051410206","quantity":4}]}""";

        var products = GisMtDocumentProducts.Parse(body);

        var product = Assert.Single(products);
        Assert.Equal("Сыр", product.Name);
        Assert.Equal("4", product.Quantity);
    }

    /// <summary>
    /// Коды маркировки берутся из cis, если он есть, иначе из списка cisList.
    /// </summary>
    [Fact]
    public void Parse_берёт_коды_маркировки()
    {
        const string body = """
            {
                "body": {
                    "products": [
                        { "name": "Сыр", "cis": "0104610051410215215Sky" },
                        { "name": "Молоко", "cisList": ["0104610051410215215A", "0104610051410215215B"] }
                    ]
                }
            }
            """;

        var products = GisMtDocumentProducts.Parse(body);

        Assert.Equal("0104610051410215215Sky", products[0].Cis);
        Assert.Equal("0104610051410215215A, 0104610051410215215B", products[1].Cis);
    }

    /// <summary>
    /// Пустое, не-JSON тело и ответ без массива товаров дают пустой состав, а не исключение.
    /// </summary>
    [Fact]
    public void Parse_пустой_состав_вместо_ошибки()
    {
        Assert.Empty(GisMtDocumentProducts.Parse(null));
        Assert.Empty(GisMtDocumentProducts.Parse(""));
        Assert.Empty(GisMtDocumentProducts.Parse("not-json"));
        Assert.Empty(GisMtDocumentProducts.Parse("""{"body":{}}"""));
    }
}
