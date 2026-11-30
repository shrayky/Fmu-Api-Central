using Domain.GisMt;

namespace Domain.Tests;

public class GisMtReceiptStatusInfoTests
{
    [Fact]
    public void Статус_и_строки_ошибок_из_ответа_doc_info()
    {
        var info = GisMtReceiptStatusInfo.Parse("""
            {"status":"CHECKED_NOT_OK","errors":["Код не найден","Код не уникален"]}
            """);

        Assert.True(info.IsSuccess);
        Assert.Equal("CHECKED_NOT_OK", info.Value.Status);
        Assert.Equal("Код не найден; Код не уникален", info.Value.Text);
    }

    /// <summary>
    /// Ошибки приходят и объектами: текст берётся из первого непустого поля.
    /// </summary>
    [Fact]
    public void Ошибки_объектами_и_полем_error_message()
    {
        var info = GisMtReceiptStatusInfo.Parse("""
            {"status":"PARSE_ERROR","errorMessage":"Документ не разобран",
             "errors":[{"code":16,"message":"Код не уникален"},{"description":"Код не найден"}]}
            """);

        Assert.True(info.IsSuccess);
        Assert.Equal("PARSE_ERROR", info.Value.Status);
        Assert.Equal("Документ не разобран; Код не уникален; Код не найден", info.Value.Text);
    }

    [Fact]
    public void Массив_с_одним_документом_читается_как_объект()
    {
        var info = GisMtReceiptStatusInfo.Parse("""
            [{"status":"checked_ok"}]
            """);

        Assert.True(info.IsSuccess);
        Assert.Equal("CHECKED_OK", info.Value.Status);
        Assert.Equal(string.Empty, info.Value.Text);
    }

    [Theory]
    [InlineData("", "пустое тело")]
    [InlineData("   ", "пустое тело")]
    [InlineData("не json", "не JSON")]
    [InlineData("{}", "без статуса")]
    [InlineData("[]", "пустой массив")]
    public void Кривой_ответ_даёт_отказ(string body, string expected)
    {
        var info = GisMtReceiptStatusInfo.Parse(body);

        Assert.True(info.IsFailure);
        Assert.Contains(expected, info.Error);
    }
}
