using Domain.GisMt;
using Domain.GisMt.Entity;

namespace Domain.Tests;

/// <summary>
/// Закладка — конец последней целиком прочитанной порции. Обрыв посередине порции
/// пропускает непрочитанные марки: bookmark у CouchDB указывает на конец _find.
/// </summary>
public class GisMtMarkPageTests
{
    [Fact]
    public async Task Следующая_порция_продолжается_закладкой_последней_целой_порции()
    {
        var marks = Enumerable.Range(0, 30)
            .Select(index => new GisMtMarkEntity
            {
                Id = index.ToString(),
                Gtin = index % 3 == 0 ? "" : "046",
                SGtin = index % 3 == 0 ? "" : "s" + index,
                Status = GisMtMarkFilter.IntroducedStatus,
                ExpireDate = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
            })
            .ToList();

        var cursors = new List<string?>();
        var first = await GisMtMarkPage.Collect(null, 5, Read, Shown);

        Assert.Equal(["1", "2", "4", "5", "7", "8"], first.Rows.Select(mark => mark.Id).ToArray());
        Assert.Equal("10", first.Bookmark);
        Assert.Equal([null, "5"], cursors);
        Assert.True(first.HasMore);

        var second = await GisMtMarkPage.Collect(first.Bookmark, 5, Read, Shown);
        Assert.Empty(first.Rows.Select(mark => mark.Id).Intersect(second.Rows.Select(mark => mark.Id)));

        Task<(IReadOnlyList<GisMtMarkEntity> Docs, string Bookmark)> Read(string? cursor, int take)
        {
            cursors.Add(cursor);
            var start = string.IsNullOrEmpty(cursor) ? 0 : int.Parse(cursor);
            IReadOnlyList<GisMtMarkEntity> docs = marks.Skip(start).Take(take).ToList();
            return Task.FromResult((docs, (start + docs.Count).ToString()));
        }

        bool Shown(GisMtMarkEntity mark) =>
            GisMtMarkFilter.Shown(mark, "all", "all", new DateTime(2026, 11, 18, 0, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Пустые_коды_не_читаются_дальше_десяти_порций()
    {
        var calls = 0;

        var page = await GisMtMarkPage.Collect(
            null,
            50,
            (cursor, take) =>
            {
                calls++;
                var start = string.IsNullOrEmpty(cursor) ? 0 : int.Parse(cursor);
                IReadOnlyList<GisMtMarkEntity> chunk = Enumerable.Range(start, take)
                    .Select(index => new GisMtMarkEntity { Id = index.ToString() })
                    .ToList();
                return Task.FromResult((chunk, (start + take).ToString()));
            },
            _ => false);

        Assert.Equal(GisMtMarkPage.MaxBatches, calls);
        Assert.Equal((50 * GisMtMarkPage.MaxBatches).ToString(), page.Bookmark);
        Assert.Empty(page.Rows);
        Assert.True(page.HasMore);
    }

    [Fact]
    public async Task Та_же_закладка_не_запрашивается_повторно()
    {
        var calls = 0;

        var page = await GisMtMarkPage.Collect(
            "same",
            5,
            (_, _) =>
            {
                calls++;
                IReadOnlyList<GisMtMarkEntity> docs = [new GisMtMarkEntity { Id = "1", Gtin = "046", SGtin = "s" }];
                return Task.FromResult((docs, "same"));
            },
            _ => true);

        Assert.Equal(1, calls);
        Assert.Equal("same", page.Bookmark);
        Assert.False(page.HasMore);
    }
}
