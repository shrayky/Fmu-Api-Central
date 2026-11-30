using CSharpFunctionalExtensions;
using Domain.GisMt;
using Domain.GisMt.Entity;

namespace Application.Tests;

public class GisMtDocumentCardTests
{
    /// <summary>
    /// Выключенная база и сбой чтения идут в тот же канал, что список документов: это не 404.
    /// </summary>
    [Fact]
    public void Ошибка_чтения_карточки_не_отсутствие_номера()
    {
        var loaded = Result.Failure<GisMtDocumentEntity?>("БД недоступна сейчас");

        Assert.False(GisMtDocumentCard.IsMissing(loaded));
        Assert.Equal("БД недоступна сейчас", GisMtDocumentCard.ReadError(loaded));
    }

    /// <summary>
    /// NotFound только когда база ответила и номера в ней нет.
    /// </summary>
    [Fact]
    public void Нет_номера_только_при_успешном_чтении()
    {
        var loaded = Result.Success<GisMtDocumentEntity?>(null);

        Assert.True(GisMtDocumentCard.IsMissing(loaded));
        Assert.Null(GisMtDocumentCard.ReadError(loaded));
    }
}
