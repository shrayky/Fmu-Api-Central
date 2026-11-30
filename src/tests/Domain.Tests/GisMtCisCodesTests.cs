using Domain.GisMt;

namespace Domain.Tests;

public class GisMtCisCodesTests
{
    /// <summary>
    /// Хвост после разделителя GS — криптознак, а не часть КИ: в сравнении участвует короткая часть.
    /// </summary>
    [Theory]
    [InlineData("0104607015490015215U:KH'o*ONXJN\u001d91AAAA", "0104607015490015215U:KH'o*ONXJN")]
    [InlineData("0104607015490015215U:KH'o*ONXJN\\u001d91AAAA", "0104607015490015215U:KH'o*ONXJN")]
    [InlineData("\u001d0104607015490015215U:KH'o*ONXJN", "0104607015490015215U:KH'o*ONXJN")]
    [InlineData("  0104607015490015215U:KH'o*ONXJN  ", "0104607015490015215U:KH'o*ONXJN")]
    public void Хвост_после_GS_отбрасывается(string cis, string expected)
    {
        Assert.Equal(expected, GisMtCisCodes.Normalize(cis));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Пустой_код_остаётся_пустым(string? cis)
    {
        Assert.Equal(string.Empty, GisMtCisCodes.Normalize(cis));
    }
}
