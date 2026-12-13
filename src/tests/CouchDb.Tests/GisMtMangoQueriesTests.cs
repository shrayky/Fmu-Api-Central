using System.Text.Json;
using CouchDb.DatabaseScheme;
using CouchDb.Repositories;
using CSharpFunctionalExtensions;
using Domain.GisMt;
using Domain.GisMt.Entity;

namespace CouchDb.Tests;

/// <summary>
/// Сортировка mango должна повторять поля индекса с начала и в одном направлении, иначе CouchDB отвечает no_usable_index.
/// </summary>
public class GisMtMangoQueriesTests
{
    [Theory]
    [InlineData("", "", "data.createdAt")]
    [InlineData("7701", "", "data.organisationInn|data.createdAt")]
    [InlineData("", "draft", "data.status|data.createdAt")]
    [InlineData("7701", "draft", "data.organisationInn|data.status|data.createdAt")]
    public void Акт_сортируется_полями_своего_индекса(string inn, string status, string fields)
    {
        var query = GisMtReceiptQuery.Search(inn, status, before: null, pageSize: 50);

        AssertIndexedSort(DatabaseNames.GisMtReceipts, query, "desc", fields.Split('|'));
        Assert.Equal(0, query["skip"]);
        Assert.Equal(50, query["limit"]);
    }

    /// <summary>
    /// Опрос статусов отбирает отправленные акты окна: равенства ИНН и статуса стоят перед createdAt.
    /// </summary>
    [Fact]
    public void Отправленные_акты_окна_опрашиваются_по_своему_индексу()
    {
        var createdAfter = new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);
        var query = GisMtReceiptQuery.Pending("7701", createdAfter, bookmark: null, 20);

        AssertIndexedSort(
            DatabaseNames.GisMtReceipts,
            query,
            "desc",
            ["data.organisationInn", "data.status", "data.createdAt"]);

        var selector = Assert.IsType<Dictionary<string, object>>(query["selector"]);
        Assert.Equal(GisMtReceiptStatus.Sent, selector["data.status"]);
        var created = Assert.IsType<Dictionary<string, object>>(selector["data.createdAt"]);
        Assert.Equal(createdAfter, created["$gte"]);
        Assert.Equal(20, query["limit"]);
        Assert.False(query.ContainsKey("bookmark"));
    }

    /// <summary>
    /// Вторая страница опроса идёт с закладкой, но с тем же индексом: смена полей sort
    /// после первой страницы дала бы no_usable_index.
    /// </summary>
    [Fact]
    public void Страница_опроса_статусов_сохраняет_закладку_и_порядок_индекса()
    {
        var query = GisMtReceiptQuery.Pending(
            "7701",
            new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc),
            bookmark: "bookmark-1",
            20);

        AssertIndexedSort(
            DatabaseNames.GisMtReceipts,
            query,
            "desc",
            ["data.organisationInn", "data.status", "data.createdAt"]);
        Assert.Equal("bookmark-1", query["bookmark"]);
        Assert.Equal(20, query["limit"]);
    }

    /// <summary>
    /// Отбор «ожидают статус ГИС МТ» идёт по тому же индексу ИНН и статуса, только с верхней
    /// границей createdAt и закладкой; фильтр неокончательного статуса остаётся в памяти.
    /// </summary>
    [Fact]
    public void Ожидающие_статус_акты_листаются_по_своему_индексу()
    {
        var before = new DateTime(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
        var query = GisMtReceiptQuery.Awaiting("7701", before, "bookmark-2", 50);

        AssertIndexedSort(
            DatabaseNames.GisMtReceipts,
            query,
            "desc",
            ["data.organisationInn", "data.status", "data.createdAt"]);

        var selector = Assert.IsType<Dictionary<string, object>>(query["selector"]);
        Assert.Equal(GisMtReceiptStatus.Sent, selector["data.status"]);
        var created = Assert.IsType<Dictionary<string, object>>(selector["data.createdAt"]);
        Assert.Equal(before, created["$lte"]);
        Assert.Equal("bookmark-2", query["bookmark"]);
        Assert.Equal(50, query["limit"]);
    }

    [Theory]
    [InlineData("", "", "data.loadedAt")]
    [InlineData("7701", "", "data.organisationInn|data.loadedAt")]
    [InlineData("", "CHECKED_OK", "data.status|data.loadedAt")]
    [InlineData("7701", "CHECKED_OK", "data.organisationInn|data.status|data.loadedAt")]
    public void Документ_сортируется_полями_своего_индекса(string inn, string status, string fields)
    {
        var query = GisMtDocumentQuery.Search(inn, status, before: null, pageSize: 50);

        AssertIndexedSort(DatabaseNames.GisMtDocuments, query, "desc", fields.Split('|'));
    }

    [Theory]
    [InlineData("", "", "", "data.createdAt")]
    [InlineData("7701", "", "", "data.organizationId|data.createdAt")]
    [InlineData("", "doc/list", "", "data.method|data.createdAt")]
    [InlineData("", "", "true", "data.completed|data.createdAt")]
    [InlineData("7701", "doc/list", "", "data.organizationId|data.method|data.createdAt")]
    [InlineData("7701", "", "false", "data.organizationId|data.completed|data.createdAt")]
    [InlineData("", "doc/list", "true", "data.method|data.completed|data.createdAt")]
    [InlineData("7701", "doc/list", "false", "data.organizationId|data.method|data.completed|data.createdAt")]
    public void Журнал_сортируется_полями_своего_индекса(
        string organizationId,
        string method,
        string completed,
        string fields)
    {
        var query = GisMtRequestListQuery.Page(new GisMtRequestQuery
        {
            OrganizationId = organizationId,
            Method = method,
            Completed = completed.Length == 0 ? null : bool.Parse(completed),
            Skip = 50,
            Limit = 50
        });

        AssertIndexedSort(DatabaseNames.GisMtRequests, query, "desc", fields.Split('|'));
        Assert.Equal(50, query["skip"]);
        Assert.Equal(51, query["limit"]);
    }

    [Fact]
    public void Курсор_документа_включает_ту_же_дату_загрузки()
    {
        var before = new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);
        var query = GisMtDocumentQuery.Search("7701", "", before, 50);
        var selector = Assert.IsType<Dictionary<string, object>>(query["selector"]);
        var loaded = Assert.IsType<Dictionary<string, object>>(selector["data.loadedAt"]);

        Assert.Equal(before, loaded["$lte"]);
        Assert.False(loaded.ContainsKey("$lt"));
    }

    [Fact]
    public void Курсор_акта_включает_ту_же_дату()
    {
        var before = new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);
        var query = GisMtReceiptQuery.Search("7701", "draft", before, 50);
        var selector = Assert.IsType<Dictionary<string, object>>(query["selector"]);
        var created = Assert.IsType<Dictionary<string, object>>(selector["data.createdAt"]);

        Assert.Equal(before, created["$lte"]);
        Assert.False(created.ContainsKey("$lt"));
    }

    /// <summary>
    /// Весь проход УПД пишет один LoadedAt. Вторая страница должна увидеть второй номер той же даты.
    /// </summary>
    [Fact]
    public async Task Два_документа_одной_даты_видны_на_соседних_страницах()
    {
        var at = new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);
        var docs = new[]
        {
            new GisMtDocumentEntity { Id = "a", Number = "a", LoadedAt = at },
            new GisMtDocumentEntity { Id = "b", Number = "b", LoadedAt = at }
        };

        var first = await Page(docs, before: null, beforeNumber: null, pageSize: 1);
        var edge = Assert.Single(first);
        var second = await Page(docs, edge.LoadedAt, edge.Number, pageSize: 1);

        Assert.Equal("b", Assert.Single(second).Number);
    }

    /// <summary>
    /// Пять строк одной даты длиннее одного удвоения лимита (страница 1 даёт окно 2).
    /// Окно растёт, пока не вберёт всю эту дату и следующую более старую страницу.
    /// </summary>
    [Fact]
    public async Task Окно_одной_даты_растёт_дальше_одного_удвоения()
    {
        var at = new DateTime(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);
        var docs = new[]
        {
            new GisMtDocumentEntity { Id = "a", Number = "a", LoadedAt = at },
            new GisMtDocumentEntity { Id = "b", Number = "b", LoadedAt = at },
            new GisMtDocumentEntity { Id = "c", Number = "c", LoadedAt = at },
            new GisMtDocumentEntity { Id = "d", Number = "d", LoadedAt = at },
            new GisMtDocumentEntity { Id = "e", Number = "e", LoadedAt = at },
            new GisMtDocumentEntity { Id = "f", Number = "f", LoadedAt = at.AddMinutes(-1) }
        };
        var limits = new List<int>();

        var loaded = await MangoWindow.Read(
            before: null,
            pageSize: 1,
            limit =>
            {
                limits.Add(limit);
                return Task.FromResult(Result.Success(Apply(docs, GisMtDocumentQuery.Search("", "", null, limit))));
            },
            document => document.LoadedAt);

        Assert.True(loaded.IsSuccess);
        Assert.Contains(limits, limit => limit > 2);
        Assert.Equal(["a", "b", "c", "d", "e", "f"], loaded.Value.Select(document => document.Number).ToArray());
    }

    [Fact]
    public void Резерв_кодов_идёт_двумя_запросами_без_or()
    {
        foreach (var status in new[] { GisMtReceiptStatus.Draft, GisMtReceiptStatus.Sending })
        {
            var query = GisMtReceiptQuery.Active("7701", status, bookmark: null, limit: 100);

            AssertIndexedSort(
                DatabaseNames.GisMtReceipts,
                query,
                "desc",
                ["data.organisationInn", "data.status", "data.createdAt"]);
            Assert.DoesNotContain("$or", JsonSerializer.Serialize(query), StringComparison.Ordinal);
            Assert.Equal(100, query["limit"]);
            Assert.False(query.ContainsKey("bookmark"));
        }
    }

    /// <summary>
    /// Страница _find короче полного резерва: код со 101-й строки тоже занят.
    /// </summary>
    [Fact]
    public async Task Код_после_сотой_строки_остаётся_в_резерве()
    {
        var result = await GisMtReceiptQuery.ReadCises((status, bookmark, limit) =>
        {
            if (status == GisMtReceiptStatus.Sending)
                return Task.FromResult(Result.Success(new GisMtReceiptQuery.Batch([], null)));

            if (bookmark is null)
            {
                var rows = Enumerable.Range(0, limit).Select(index => Receipt("c" + index)).ToList();
                return Task.FromResult(Result.Success(new GisMtReceiptQuery.Batch(rows, "next")));
            }

            return Task.FromResult(Result.Success(new GisMtReceiptQuery.Batch([Receipt("c100")], null)));
        });

        Assert.True(result.IsSuccess);
        Assert.Contains("c100", result.Value);
        Assert.Contains("c0", result.Value);
    }

    [Fact]
    public void Журнал_с_периодом_оставляет_равенства_перед_временем()
    {
        var query = GisMtRequestListQuery.Page(new GisMtRequestQuery
        {
            OrganizationId = "7701",
            From = DateTimeOffset.FromUnixTimeSeconds(10),
            To = DateTimeOffset.FromUnixTimeSeconds(20),
            Limit = 10
        });

        AssertIndexedSort(DatabaseNames.GisMtRequests, query, "desc", ["data.organizationId", "data.createdAt"]);
        var selector = Assert.IsType<Dictionary<string, object>>(query["selector"]);
        var created = Assert.IsType<Dictionary<string, object>>(selector["data.createdAt"]);
        Assert.Equal(10L, created["$gte"]);
        Assert.Equal(20L, created["$lte"]);
    }

    private static async Task<List<GisMtDocumentLine>> Page(
        IReadOnlyList<GisMtDocumentEntity> docs,
        DateTime? before,
        string? beforeNumber,
        int pageSize)
    {
        var loaded = await MangoWindow.Read(
            before,
            pageSize,
            limit => Task.FromResult(Result.Success(Apply(docs, GisMtDocumentQuery.Search("", "", before, limit)))),
            document => document.LoadedAt);

        return GisMtDocumentPage.Merge(
            loaded.Value.Select(document => new GisMtDocumentLine
            {
                Kind = "upd",
                Id = document.Id,
                Number = document.Number,
                Date = document.DocDate,
                LoadedAt = document.LoadedAt
            }),
            [],
            before,
            beforeNumber,
            pageSize);
    }

    /// <summary>
    /// Как _find: одна граница по дате и limit. При равной дате меньший номер идёт первым,
    /// чтобы короткое окно снова вернуло уже показанную строку.
    /// </summary>
    private static List<GisMtDocumentEntity> Apply(
        IReadOnlyList<GisMtDocumentEntity> docs,
        Dictionary<string, object> query)
    {
        var selector = Assert.IsType<Dictionary<string, object>>(query["selector"]);
        var loaded = Assert.IsType<Dictionary<string, object>>(selector["data.loadedAt"]);
        IEnumerable<GisMtDocumentEntity> rows = docs;

        if (loaded.TryGetValue("$lt", out var lt))
            rows = rows.Where(row => row.LoadedAt < (DateTime)lt);
        else if (loaded.TryGetValue("$lte", out var lte))
            rows = rows.Where(row => row.LoadedAt <= (DateTime)lte);

        return rows
            .OrderByDescending(row => row.LoadedAt)
            .ThenBy(row => row.Number, StringComparer.Ordinal)
            .Take(Convert.ToInt32(query["limit"]))
            .ToList();
    }

    private static GisMtReceiptEntity Receipt(string cis) => new()
    {
        OrganisationInn = "7701",
        Status = GisMtReceiptStatus.Draft,
        Lines = [new GisMtReceiptLine { Cis = cis }]
    };

    private static void AssertIndexedSort(
        string database,
        Dictionary<string, object> query,
        string direction,
        string[] fields)
    {
        var sort = Assert.IsType<Dictionary<string, string>[]>(query["sort"]);
        Assert.Equal(fields, sort.Select(item => Assert.Single(item.Keys)).ToArray());
        Assert.All(sort, item => Assert.Equal(direction, Assert.Single(item.Values)));

        var schema = DatabaseIndexes.DatabaseIndexSchema()[database];
        Assert.Contains(schema, index => index.Index.Fields.SequenceEqual(fields));

        var selector = Assert.IsType<Dictionary<string, object>>(query["selector"]);
        Assert.All(fields, field => Assert.Contains(field, selector.Keys));
    }
}
