using CSharpFunctionalExtensions;
using Domain.GisMt;

namespace Domain.Tests;

public class GisMtDocumentPageTests
{
    private static readonly DateTime Noon = new(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// 60 УПД новее 10 актов: первая страница — 50 УПД, вторая — хвост УПД и все акты, без повтора первой.
    /// </summary>
    [Fact]
    public void Вторая_страница_добирает_хвост_УПД_и_акты()
    {
        var upd = Enumerable.Range(0, 60)
            .Select(index => Line("upd", $"u{index:D2}", Noon.AddMinutes(60 - index), "CHECKED_OK", "CHECKED_OK"))
            .ToList();
        var receipts = Enumerable.Range(0, 10)
            .Select(index => Line("receipt", $"r{index:D2}", Noon.AddDays(-1).AddMinutes(-index), "draft", "Черновик"))
            .ToList();

        var first = GisMtDocumentPage.Merge(upd, receipts, before: null, beforeNumber: null, pageSize: 50);
        var edge = first[^1];
        var second = GisMtDocumentPage.Merge(upd, receipts, edge.LoadedAt, edge.Number, pageSize: 50);

        Assert.Equal(50, first.Count);
        Assert.All(first, row => Assert.Equal("upd", row.Kind));
        Assert.Equal(20, second.Count);
        Assert.Equal(10, second.Count(row => row.Kind == "upd"));
        Assert.Equal(10, second.Count(row => row.Kind == "receipt"));
        Assert.Empty(second.Select(row => row.Number).Intersect(first.Select(row => row.Number)));
    }

    /// <summary>
    /// Фильтр акта сравнивается с кодом. Русская подпись на экране в запрос не подставляется.
    /// </summary>
    [Fact]
    public void Фильтр_draft_не_ищет_подпись_Черновик()
    {
        var receipt = Line("receipt", "r1", Noon, "draft", "Черновик");

        Assert.Equal("draft", receipt.Status);
        Assert.Equal("Черновик", receipt.StatusLabel);
        Assert.True(GisMtDocumentPage.MatchesStatus(receipt.Status, "draft"));
        Assert.False(GisMtDocumentPage.MatchesStatus(receipt.Status, "Черновик"));
        Assert.True(GisMtDocumentPage.MatchesStatus(receipt.Status, "  "));
    }

    [Fact]
    public void Ошибка_чтения_документов_не_пустой_список()
    {
        var page = GisMtDocumentPage.Open(
            Result.Failure<IEnumerable<GisMtDocumentLine>>("БД недоступна сейчас"),
            Result.Success<IEnumerable<GisMtDocumentLine>>([]),
            before: null,
            beforeNumber: null,
            pageSize: 50);

        Assert.True(page.IsFailure);
        Assert.Equal("БД недоступна сейчас", page.Error);
    }

    [Fact]
    public void Ошибка_чтения_актов_не_пустой_список()
    {
        var page = GisMtDocumentPage.Open(
            Result.Success<IEnumerable<GisMtDocumentLine>>([Line("upd", "u1", Noon, "CHECKED_OK", "CHECKED_OK")]),
            Result.Failure<IEnumerable<GisMtDocumentLine>>("Ошибка запроса к БД"),
            before: null,
            beforeNumber: null,
            pageSize: 50);

        Assert.True(page.IsFailure);
        Assert.Equal("Ошибка запроса к БД", page.Error);
    }

    /// <summary>
    /// Дата документа не двигает курсор: экран показывает дату УПД, а порядок и граница страницы идут по загрузке.
    /// </summary>
    [Fact]
    public void Дата_документа_не_двигает_курсор()
    {
        GisMtDocumentLine Row(string number, DateTime date, DateTime loadedAt) => new()
        {
            Kind = "upd",
            Id = number,
            Number = number,
            Date = date,
            LoadedAt = loadedAt,
            Status = "CHECKED_OK",
            StatusLabel = "CHECKED_OK"
        };

        var older = Row("u1", Noon.AddMonths(-1), Noon);
        var newer = Row("u2", Noon.AddDays(2), Noon.AddMinutes(-1));

        var page = GisMtDocumentPage.Merge([older, newer], [], before: null, beforeNumber: null, pageSize: 50);

        Assert.Equal(["u1", "u2"], page.Select(row => row.Number).ToArray());
        Assert.Equal(new DateTime(2026, 10, 18, 12, 0, 0, DateTimeKind.Utc), page[0].Date);

        var next = GisMtDocumentPage.Merge([older, newer], [], page[^1].LoadedAt, page[^1].Number, pageSize: 50);
        Assert.Empty(next);
    }

    /// <summary>
    /// В таблице документов группа подписана по-русски; код, которого нет в справочнике, показывается как есть.
    /// </summary>
    [Fact]
    public void Строка_документа_отдаёт_русское_название_группы()
    {
        Assert.Equal("Безалкогольные напитки", new GisMtDocumentLine { ProductGroup = "softdrinks" }.ProductGroupName);
        Assert.Equal("Вода", new GisMtDocumentLine { ProductGroup = " water " }.ProductGroupName);
        Assert.Equal("unknown-group", new GisMtDocumentLine { ProductGroup = "unknown-group" }.ProductGroupName);
        Assert.Equal("", new GisMtDocumentLine().ProductGroupName);
    }

    private static GisMtDocumentLine Line(
        string kind,
        string number,
        DateTime date,
        string status,
        string statusLabel) => new()
    {
        Kind = kind,
        Id = number,
        Number = number,
        Date = date,
        LoadedAt = date,
        Status = status,
        StatusLabel = statusLabel
    };
}
