using Domain.GisMt;

namespace Domain.Tests;

public class GisMtOsuCodesTests
{
    /// <summary>
    /// НомУпак весового ОСУ — GTIN, количество и вес, а не КИ. cises/info такой строки не знает.
    /// </summary>
    [Theory]
    [InlineData("020462711280010437263103000120146")]
    [InlineData("020462711280043237113103000046336")]
    [InlineData("020462711280278837373103000096342")]
    [InlineData("02046301601714853743103000004200")]
    [InlineData("02046000000000003720")]
    public void Код_ОСУ_распознаётся(string code)
    {
        Assert.True(GisMtOsuCodes.Is(code));
    }

    /// <summary>
    /// КИ и обрывок регулярного выражения кодом ОСУ не являются: их по-прежнему надо спрашивать в cises/info.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0104607015490015215U:KH'o*ONXJN")]
    [InlineData("020460000000000037")]
    [InlineData("020460000000000037123456789")]
    [InlineData("0204630160171485374310300000420")]
    public void КИ_и_обрывок_кодом_ОСУ_не_считаются(string? code)
    {
        Assert.False(GisMtOsuCodes.Is(code));
    }
}
