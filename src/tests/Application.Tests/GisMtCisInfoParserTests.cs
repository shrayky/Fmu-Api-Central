using Application.GisMt.Services;

namespace Application.Tests;

public class GisMtCisInfoParserTests
{
    /// <summary>
    /// Пустое тело, не-JSON, не-объект и объект без массива result — отказ, а не последняя пустая страница.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-json")]
    [InlineData("[]")]
    [InlineData("""{"isLastPage":true}""")]
    [InlineData("""{"result":{}}""")]
    public void Кривой_ответ_поиска_даёт_отказ(string body)
    {
        var page = GisMtCisInfoParser.ParseSearch(body);

        Assert.True(page.IsFailure);
        Assert.False(string.IsNullOrWhiteSpace(page.Error));
    }

    /// <summary>
    /// Последняя страница — объект с result и isLastPage: true; пустой массив тоже настоящая последняя страница.
    /// </summary>
    [Fact]
    public void Последняя_пустая_страница_поиска_читается()
    {
        var page = GisMtCisInfoParser.ParseSearch("""{"isLastPage":true,"result":[]}""");

        Assert.True(page.IsSuccess);
        Assert.True(page.Value.IsLastPage);
        Assert.Empty(page.Value.Items);
    }

    [Fact]
    public void Страница_поиска_отдаёт_коды_и_курсор()
    {
        var page = GisMtCisInfoParser.ParseSearch(
            """{"isLastPage":false,"result":[{"cis":"C1","sgtin":"S1","emissionDate":"2026-11-01T10:00:00Z"}]}""");

        Assert.True(page.IsSuccess);
        Assert.False(page.Value.IsLastPage);
        var item = Assert.Single(page.Value.Items);
        Assert.Equal("C1", item.Cis);
        Assert.Equal("S1", item.Sgtin);
        Assert.Equal("2026-11-01T10:00:00Z", item.EmissionDate);
    }

    /// <summary>
    /// Пустое или битое cises/info — отказ: пачка без данных не должна выглядеть пустой пачкой кодов.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void Кривой_ответ_cises_info_даёт_отказ(string body)
    {
        var parsed = GisMtCisInfoParser.ParseCisInfo(body);

        Assert.True(parsed.IsFailure);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    /// <summary>
    /// Пачка из одних errorCode — отказ: иначе сутки закроются, а эти коды до следующего дня не повторятся.
    /// </summary>
    [Fact]
    public void Пачка_из_одних_errorCode_даёт_отказ()
    {
        var parsed = GisMtCisInfoParser.ParseCisInfo("""[{"errorCode":"404"},{"errorCode":"404","errorMessage":"нет"}]""");

        Assert.True(parsed.IsFailure);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    /// <summary>
    /// Код с errorCode пропускается: Честный знак отказал по нему, но остальная пачка читается.
    /// </summary>
    [Fact]
    public void Код_с_errorCode_пропускается()
    {
        var parsed = GisMtCisInfoParser.ParseCisInfo("""
            [{"errorCode":"404","errorMessage":"не найден"},
             {"cisInfo":{"cis":"C1","gtin":"0461","printView":"S1","status":"INTRODUCED"}}]
            """);

        Assert.True(parsed.IsSuccess);
        var info = Assert.Single(parsed.Value);
        Assert.Equal("C1", info.Cis);
        Assert.Equal("0461", info.Gtin);
        Assert.Equal("S1", info.Sgtin);
    }

    /// <summary>
    /// packageType отличает упаковку от штучной марки: по нему подбор убирает упаковку из акта.
    /// </summary>
    [Fact]
    public void Тип_упаковки_читается()
    {
        var parsed = GisMtCisInfoParser.ParseCisInfo(
            """[{"cisInfo":{"cis":"C1","packageType":"GROUP"}},{"cisInfo":{"cis":"C2","packageType":"UNIT"}}]""");

        Assert.True(parsed.IsSuccess);
        Assert.Equal(["GROUP", "UNIT"], parsed.Value.Select(info => info.PackageType));
    }
}
