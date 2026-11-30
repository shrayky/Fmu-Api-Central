using Domain.GisMt;

namespace Domain.Tests;

public class GisMtHttpErrorTests
{
    /// <summary>
    /// Адрес doc/list с датами и четырьмя типами документов длиннее 300 символов: в текст ошибки
    /// идут только путь и код ответа, иначе обрезка срежет его раньше «вернул 500».
    /// </summary>
    [Fact]
    public void Текст_ошибки_это_путь_и_код()
    {
        var url = "https://markirovka.crpt.ru/api/v4/true-api/doc/list?pg=milk"
            + "&dateFrom=2026-11-18T00:00:00.000Z&dateTo=2026-11-25T00:00:00.000Z&limit=100&order=ASC"
            + "&documentType=UNIVERSAL_TRANSFER_DOCUMENT&documentType=UNIVERSAL_TRANSFER_DOCUMENT_FIX"
            + "&documentType=UNIVERSAL_CORRECTION_DOCUMENT&documentType=UNIVERSAL_CORRECTION_DOCUMENT_FIX";
        var error = $"{url} вернул 500: {{\"error\":\"boom\"}}";

        var text = GisMtHttpError.Text(error);

        Assert.True(error.Length > 300);
        Assert.Equal("/api/v4/true-api/doc/list вернул 500", text);
        Assert.True(text.Length < 300);
        Assert.Equal("{\"error\":\"boom\"}", GisMtHttpError.Body(error));
    }

    /// <summary>
    /// Отказ без адреса остаётся как есть, тела у него нет.
    /// </summary>
    [Fact]
    public void Ошибка_без_адреса_не_меняется()
    {
        Assert.Equal("Честный знак отказал", GisMtHttpError.Text("Честный знак отказал"));
        Assert.Equal(string.Empty, GisMtHttpError.Body("Честный знак отказал"));
    }

    /// <summary>
    /// Ответ без тела: код ответа сохраняется, тело пустое.
    /// </summary>
    [Fact]
    public void Ответ_без_тела_даёт_пустое_тело()
    {
        const string error = "https://markirovka.crpt.ru/api/v4/true-api/doc/list?pg=milk вернул 502";

        Assert.Equal("/api/v4/true-api/doc/list вернул 502", GisMtHttpError.Text(error));
        Assert.Equal(string.Empty, GisMtHttpError.Body(error));
    }
}
