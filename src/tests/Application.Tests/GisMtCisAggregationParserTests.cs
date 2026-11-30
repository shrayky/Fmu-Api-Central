using Application.GisMt.Services;

namespace Application.Tests;

public class GisMtCisAggregationParserTests
{
    /// <summary>
    /// Вложения приходят объектом «код → сведения»: ключи и есть коды вложений.
    /// </summary>
    [Fact]
    public void Вложения_объектом_читаются()
    {
        var parsed = GisMtCisAggregationParser.Parse("""{"p1":{"c1":{},"c2":{}}}""");

        Assert.True(parsed.IsSuccess);
        Assert.Equal(["c1", "c2"], parsed.Value["p1"].OrderBy(code => code));
    }

    /// <summary>
    /// Вложения массивом: строка — код, объект — сведения с полем `cis`.
    /// </summary>
    [Fact]
    public void Вложения_массивом_читаются()
    {
        var parsed = GisMtCisAggregationParser.Parse("""{"p1":["c1",{"cis":"c2"}]}""");

        Assert.True(parsed.IsSuccess);
        Assert.Equal(["c1", "c2"], parsed.Value["p1"].OrderBy(code => code));
    }

    /// <summary>
    /// Пустое или битое тело — отказ: без вложений нельзя доказать, что упаковка не повторит код в акте.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("[]")]
    public void Кривой_ответ_даёт_отказ(string body)
    {
        var parsed = GisMtCisAggregationParser.Parse(body);

        Assert.True(parsed.IsFailure);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Error));
    }

    /// <summary>
    /// Упаковка без вложений — пустой объект: такая упаковка не повторяет коды и остаётся в акте.
    /// </summary>
    [Fact]
    public void Пустой_ответ_читается()
    {
        var parsed = GisMtCisAggregationParser.Parse("{}");

        Assert.True(parsed.IsSuccess);
        Assert.Empty(parsed.Value);
    }
}
