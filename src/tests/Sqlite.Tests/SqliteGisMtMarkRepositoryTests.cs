using Domain.GisMt;
using Domain.GisMt.Entity;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Sqlite.GisMt;

namespace Sqlite.Tests;

/// <summary>
/// Страница остатков отбирает марки в запросе и продолжается с последней строки.
/// </summary>
public class SqliteGisMtMarkRepositoryTests
{
    private static readonly DateTime Now = new(2026, 11, 19, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Страница_прячет_пустые_коды_и_продолжается_без_повторов()
    {
        var repository = Repository();
        await repository.SaveRange(
        [
            Mark("empty", "", "", 10, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1)),
            Mark("a", "046", "sa", 9, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1)),
            Mark("other", "046", "so", 8, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1), inn: "0000"),
            Mark("b", "046", "sb", 7, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1)),
            Mark("c", "046", "sc", 6, "RETIRED", Now.AddDays(1)),
            Mark("d", "046", "sd", 5, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1))
        ]);

        var first = (await repository.List("7701", "milk", "", null, 2, "all", "all", Now)).Value;
        var second = (await repository.List("7701", "milk", "", first.Bookmark, 2, "all", "all", Now)).Value;

        Assert.Equal(["a", "b"], first.Rows.Select(mark => mark.Id).ToArray());
        Assert.True(first.HasMore);
        Assert.Equal(["c", "d"], second.Rows.Select(mark => mark.Id).ToArray());
        Assert.False(second.HasMore);
        Assert.Empty(first.Rows.Select(mark => mark.Id).Intersect(second.Rows.Select(mark => mark.Id)));
    }

    [Fact]
    public async Task Просрочка_и_оборот_отсекаются_запросом()
    {
        var repository = Repository();
        await repository.SaveRange(
        [
            Mark("fresh", "046", "s1", 3, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1)),
            Mark("expired", "046", "s2", 2, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1)),
            Mark("retired", "046", "s3", 1, "RETIRED", Now.AddDays(-1))
        ]);

        var page = (await repository.List("7701", "milk", "", null, 50, "yes", "yes", Now)).Value;

        Assert.Equal(["expired"], page.Rows.Select(mark => mark.Id).ToArray());
        Assert.False(page.HasMore);
    }

    [Fact]
    public async Task Отчёт_просрочки_берёт_группу_и_название_без_подстановки_GTIN()
    {
        var path = TempPath();
        var marks = new SqliteGisMtMarkRepository(path, NullLogger<SqliteGisMtMarkRepository>.Instance);
        var catalog = new SqliteGtinCatalogRepository(path, NullLogger<SqliteGtinCatalogRepository>.Instance);
        await catalog.AddRange(
        [
            new GtinCatalogEntity { Gtin = "0461", Name = "Вода", ProductGroup = "water", ProductGroupId = 13 }
        ]);

        var water = Mark("water", "0461", "s-water", 3, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1));
        water.ProductGroup = "water";
        var milk = Mark("milk", "0462", "s-milk", 2, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1));
        var fresh = Mark("fresh", "0461", "s-fresh", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1));
        fresh.ProductGroup = "water";
        var otherInn = Mark("other", "0461", "s-other", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), inn: "0000");
        otherInn.ProductGroup = "water";

        await marks.SaveRange([water, milk, fresh, otherInn]);

        var rows = await marks.ExpiredReport("7701", "water", Now);

        Assert.True(rows.IsSuccess);
        var row = Assert.Single(rows.Value);
        Assert.Equal("water", row.Id);
        Assert.Equal("Вода", row.ProductName);
        Assert.Equal("7701", row.OrganisationInn);
    }

    [Fact]
    public async Task Итоги_просрочки_считаются_по_группам_без_чтения_каждой_марки_в_ответ()
    {
        var marks = Repository();
        await marks.SaveRange(
        [
            Expired("a", "water"),
            Expired("b", "water"),
            Expired("c", "milk"),
            Fresh("d", "water"),
            Sold("e", "water")
        ]);

        var totals = await marks.ExpiredTotals("7701", "", Now);

        Assert.True(totals.IsSuccess);
        Assert.Equal(
            [("milk", 1), ("water", 2)],
            totals.Value
                .Select(row => (row.ProductGroup, row.Count))
                .OrderBy(row => row.ProductGroup)
                .ToArray());
    }

    [Fact]
    public async Task Страница_отчёта_берёт_только_свою_группу_и_сообщает_сколько_всего()
    {
        var marks = Repository();
        await marks.SaveRange(
        [
            Expired("a", "water", days: -3),
            Expired("b", "water", days: -2),
            Expired("c", "water", days: -1),
            Expired("d", "milk"),
            Fresh("e", "water"),
            Sold("f", "water")
        ]);

        var first = await marks.ExpiredReportPage("7701", "water", 0, 2, Now);
        var second = await marks.ExpiredReportPage("7701", "water", 2, 2, Now);
        var missing = await marks.ExpiredReportPage("", "water", 0, 2, Now);

        Assert.True(first.IsSuccess);
        Assert.Equal(3, first.Value.Total);
        Assert.Equal(["a", "b"], first.Value.Rows.Select(row => row.Id).ToArray());
        Assert.Equal(["c"], second.Value.Rows.Select(row => row.Id).ToArray());
        Assert.True(missing.IsFailure);
    }

    [Fact]
    public async Task Списание_берёт_только_просроченные_непроданные_в_обороте()
    {
        var repository = Repository();
        await repository.SaveRange(
        [
            Mark("hit", "046", "s1", 4, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1)),
            Mark("sold", "046", "s2", 3, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), sold: true),
            Mark("fresh", "046", "s3", 2, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1)),
            Mark("retired", "046", "s4", 1, "RETIRED", Now.AddDays(-1))
        ]);

        var rows = await repository.ExpiredUnsold("7701", Now, 10);

        Assert.True(rows.IsSuccess);
        Assert.Equal(["hit"], rows.Value.Select(mark => mark.Id).ToArray());
    }

    [Fact]
    public async Task Очистка_берёт_старые_вне_оборота()
    {
        var repository = Repository();
        var utcNow = DateTime.UtcNow;
        var old = utcNow.AddDays(-40);
        await repository.SaveRange(
        [
            Mark("sold", "046", "s1", 1, GisMtMarkFilter.IntroducedStatus, utcNow.AddDays(1), sold: true, loadedAt: old),
            Mark("retired", "046", "s2", 2, "RETIRED", utcNow.AddDays(-1), loadedAt: old),
            Mark("expired-in-circulation", "046", "s3", 3, GisMtMarkFilter.IntroducedStatus, utcNow.AddDays(-1), loadedAt: old),
            Mark("unknown", "046", "s4", 4, string.Empty, utcNow.AddDays(-1), loadedAt: old),
            Mark("fresh-in-circulation", "046", "s5", 5, GisMtMarkFilter.IntroducedStatus, utcNow.AddDays(1), loadedAt: old),
            Mark("recent", "046", "s6", 6, GisMtMarkFilter.IntroducedStatus, utcNow.AddDays(1), sold: true, loadedAt: utcNow),
            Mark("foreign", "046", "s7", 7, "RETIRED", utcNow.AddDays(-1), inn: "9999", sold: true, loadedAt: old)
        ]);

        var rows = await repository.GetForCleanup("7701", utcNow.AddDays(-30), 10);

        Assert.True(rows.IsSuccess);
        Assert.Equal(["retired", "sold"], rows.Value.Select(mark => mark.Id).OrderBy(id => id).ToArray());
    }

    /// <summary>
    /// Сбой файла не выглядит как «чистить нечего»: иначе проход закроет день.
    /// </summary>
    [Fact]
    public async Task Ошибка_чтения_страницы_остатков_не_пустой_успех()
    {
        var path = TempPath();
        var repository = new SqliteGisMtMarkRepository(path, NullLogger<SqliteGisMtMarkRepository>.Instance);
        SqliteConnection.ClearAllPools();
        File.WriteAllBytes(path, "not-a-database"u8.ToArray());

        var page = await repository.List("7701", "", "", null, 10, "all", "all", Now);

        Assert.True(page.IsFailure);
        Assert.False(string.IsNullOrWhiteSpace(page.Error));
    }

    [Fact]
    public async Task Ошибка_чтения_марки_не_отсутствие()
    {
        var path = TempPath();
        var repository = new SqliteGisMtMarkRepository(path, NullLogger<SqliteGisMtMarkRepository>.Instance);
        SqliteConnection.ClearAllPools();
        File.WriteAllBytes(path, "not-a-database"u8.ToArray());

        var read = await repository.Get("a");

        Assert.True(read.IsFailure);
        Assert.False(string.IsNullOrWhiteSpace(read.Error));
    }

    [Fact]
    public async Task Отсутствующая_марка_не_ошибка_чтения()
    {
        var repository = Repository();

        var missing = await repository.Get("нет");

        Assert.True(missing.IsSuccess);
        Assert.Null(missing.Value);
    }

    [Fact]
    public async Task Ошибка_чтения_очистки_не_пустой_список()
    {
        var path = TempPath();
        var repository = new SqliteGisMtMarkRepository(path, NullLogger<SqliteGisMtMarkRepository>.Instance);
        SqliteConnection.ClearAllPools();
        File.WriteAllBytes(path, "not-a-database"u8.ToArray());

        var rows = await repository.GetForCleanup("7701", DateTime.UtcNow, 10);

        Assert.True(rows.IsFailure);
        Assert.Contains("очистк", rows.Error);
    }

    [Fact]
    public async Task Сроки_годности_читаются_по_кодам_акта()
    {
        var repository = Repository();
        await repository.SaveRange(
        [
            Mark("a", "046", "sa", 2, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1)),
            Mark("b", "046", "sb", 1, GisMtMarkFilter.IntroducedStatus, null)
        ]);

        var expiries = await repository.Expiries(["cis-a", "cis-b", "cis-нет"]);

        Assert.True(expiries.IsSuccess);
        Assert.Equal(Now.AddDays(-1), expiries.Value["cis-a"]);
        Assert.False(expiries.Value.ContainsKey("cis-b"));
        Assert.False(expiries.Value.ContainsKey("cis-нет"));
    }

    /// <summary>
    /// Доступность для акта — только в обороте и не списанные: проданную или выбывшую строку
    /// надо убрать из акта, иначе Честный знак отклонит документ целиком.
    /// </summary>
    [Fact]
    public async Task Доступность_отсекает_проданные_и_выбывшие()
    {
        var repository = Repository();
        await repository.SaveRange(
        [
            Mark("a", "046", "sa", 2, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1)),
            Mark("b", "046", "sb", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), sold: true),
            Mark("c", "046", "sc", 1, "RETIRED", Now.AddDays(-1))
        ]);

        var available = await repository.AvailableCises(["cis-a", "cis-b", "cis-c", "cis-нет"]);

        Assert.True(available.IsSuccess);
        Assert.Equal(["cis-a"], available.Value);
    }

    [Fact]
    public async Task Страница_подставляет_название_из_каталога()    {
        var path = TempPath();
        var marks = new SqliteGisMtMarkRepository(path, NullLogger<SqliteGisMtMarkRepository>.Instance);
        var catalog = new SqliteGtinCatalogRepository(path, NullLogger<SqliteGtinCatalogRepository>.Instance);
        await catalog.AddRange(
        [
            new GtinCatalogEntity { Gtin = "0461", Name = "Молоко", ProductGroup = "milk", ProductGroupId = 8 },
            new GtinCatalogEntity { Gtin = "0462", Name = "  ", ProductGroup = "milk", ProductGroupId = 8 }
        ]);
        await marks.SaveRange(
        [
            Mark("named", "0461", "s1", 2, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1)),
            Mark("blank", "0462", "s2", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1))
        ]);

        var page = (await marks.List("7701", "", "", null, 10, "all", "all", Now)).Value;

        Assert.Equal("Молоко", page.Rows.Single(mark => mark.Id == "named").ProductName);
        Assert.Equal("0462", page.Rows.Single(mark => mark.Id == "blank").ProductName);
    }

    [Fact]
    public async Task Каталог_читается_пачками_и_находит_коды_целиком()
    {
        var path = TempPath();
        var catalog = new SqliteGtinCatalogRepository(path, NullLogger<SqliteGtinCatalogRepository>.Instance);
        var codes = Enumerable.Range(0, 1200).Select(index => $"0461000{index:D4}").ToList();
        await catalog.AddRange(codes.Select(code => new GtinCatalogEntity
        {
            Gtin = code,
            Name = "Товар " + code,
            ProductGroup = "milk",
            ProductGroupId = 8
        }));

        var found = await catalog.Find(codes);

        Assert.True(found.IsSuccess);
        Assert.Equal(codes.Count, found.Value.Count);
    }

    [Fact]
    public async Task Имя_владельца_не_сохраняется()
    {
        var repository = Repository();
        var mark = Mark("a", "046", "sa", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1));
        mark.OwnerName = "Владелец";

        Assert.True(await repository.Save(mark));

        Assert.Equal("", (await repository.Get("a")).Value!.OwnerName);
    }

    [Fact]
    public async Task Страница_без_группы_не_сортирует_всю_организацию()
    {
        var path = TempPath();
        var repository = new SqliteGisMtMarkRepository(path, NullLogger<SqliteGisMtMarkRepository>.Instance);
        await repository.Save(Mark("a", "046", "sa", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1)));

        using var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            EXPLAIN QUERY PLAN
            SELECT id FROM marks
            WHERE (gtin <> '' OR sgtin <> '') AND organisation_inn = '7701'
            ORDER BY info_loaded_at DESC, id DESC
            LIMIT 51
            """;

        var plan = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            plan.Add(reader.GetString(3));

        Assert.Contains(plan, line => line.Contains("marks_inn_loaded_idx", StringComparison.Ordinal));
        Assert.DoesNotContain(plan, line => line.Contains("TEMP B-TREE", StringComparison.Ordinal));
    }

    /// <summary>
    /// Поиск остатков не возвращает код, вышедший из INTRODUCED. Дочитка пишет новый статус
    /// и не ставит пометку «списана»: её ставит только отправка акта.
    /// </summary>
    [Fact]
    public async Task Дочитка_непроданных_пишет_статус_и_не_трогает_пометку()
    {
        var repository = Repository();
        var water = Mark("w1", "046", "w1", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1));
        water.ProductGroup = "water";
        var sold = Mark("s1", "046", "s1", 2, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), sold: true);
        sold.ProductGroup = "water";
        var retired = Mark("r1", "046", "r1", 3, "RETIRED", Now.AddDays(-1));
        retired.ProductGroup = "water";
        var milk = Mark("m1", "046", "m1", 4, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1));
        Assert.True(await repository.SaveRange([water, sold, retired, milk]));

        var found = await repository.UnsoldIntroduced("7701", "water");

        Assert.True(found.IsSuccess);
        Assert.Equal("w1", Assert.Single(found.Value).Id);

        var loaded = new DateTime(2026, 11, 30, 11, 0, 0, DateTimeKind.Utc);
        var expire = new DateTime(2026, 2, 23, 0, 0, 0, DateTimeKind.Utc);
        var changed = await repository.RefreshStatus(
        [
            new GisMtSoldRefresh
            {
                Id = "w1",
                Status = "WRITTEN_OFF",
                ExpireDate = expire,
                InfoLoadedAt = loaded,
                ClearSold = true
            }
        ]);

        Assert.True(changed.IsSuccess);
        Assert.Equal(1, changed.Value);
        var updated = (await repository.Get("w1")).Value!;
        Assert.False(updated.Sold);
        Assert.Equal("WRITTEN_OFF", updated.Status);
        Assert.Equal(expire, updated.ExpireDate);
        Assert.Equal(loaded, updated.InfoLoadedAt);

        var kept = await repository.RefreshStatus(
        [
            new GisMtSoldRefresh
            {
                Id = "s1",
                Status = "WRITTEN_OFF",
                ExpireDate = expire,
                InfoLoadedAt = loaded
            }
        ]);

        Assert.Equal(0, kept.Value);
        var stillSold = (await repository.Get("s1")).Value!;
        Assert.True(stillSold.Sold);
        Assert.Equal(GisMtMarkFilter.IntroducedStatus, stillSold.Status);
    }

    /// <summary>
    /// Повторный поиск INTRODUCED пометку не снимает. Сверка списанных идёт отдельным обновлением:
    /// снимает её, только если Честный знак подтвердил оборот, и пишет новый статус, если оборот кончился.
    /// </summary>
    [Fact]
    public async Task Списанные_в_обороте_снимают_пометку_только_когда_оборот_подтверждён()
    {
        var repository = Repository();
        Assert.True(await repository.SaveRange(
        [
            Mark("s1", "046", "s1", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), sold: true),
            Mark("s2", "046", "s2", 2, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), inn: "7702", sold: true),
            Mark("s3", "046", "s3", 3, "RETIRED", Now.AddDays(-1), sold: true),
            Mark("s4", "046", "s4", 4, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1))
        ]));

        var found = await repository.SoldIntroduced("7701");

        Assert.True(found.IsSuccess);
        Assert.Equal("s1", Assert.Single(found.Value).Id);

        var loaded = new DateTime(2026, 11, 30, 4, 0, 0, DateTimeKind.Utc);
        var expire = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var cleared = await repository.RefreshSold(
        [
            new GisMtSoldRefresh
            {
                Id = "s1",
                Status = GisMtMarkFilter.IntroducedStatus,
                ExpireDate = expire,
                InfoLoadedAt = loaded,
                ClearSold = true
            }
        ]);

        Assert.True(cleared.IsSuccess);
        Assert.Equal(1, cleared.Value);
        var updated = (await repository.Get("s1")).Value!;
        Assert.False(updated.Sold);
        Assert.Equal(GisMtMarkFilter.IntroducedStatus, updated.Status);
        Assert.Equal(expire, updated.ExpireDate);
        Assert.Equal(loaded, updated.InfoLoadedAt);

        Assert.True(await repository.Save(
            Mark("s5", "046", "s5", 5, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), sold: true)));
        var kept = await repository.RefreshSold(
        [
            new GisMtSoldRefresh
            {
                Id = "s5",
                Status = "RETIRED",
                ExpireDate = expire,
                InfoLoadedAt = loaded,
                ClearSold = false
            }
        ]);

        Assert.Equal(0, kept.Value);
        var withdrawn = (await repository.Get("s5")).Value!;
        Assert.True(withdrawn.Sold);
        Assert.Equal("RETIRED", withdrawn.Status);
        Assert.Equal(loaded, withdrawn.InfoLoadedAt);
    }

    [Fact]
    public async Task Повторный_INTRODUCED_не_снимает_Sold()
    {
        var repository = Repository();
        Assert.True(await repository.SaveRange(
        [
            Mark("s1", "046", "s1", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), sold: true)
        ]));

        Assert.True(await repository.SaveRange(
        [
            Mark("s1", "046", "s1", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), sold: false)
        ]));

        Assert.True((await repository.Get("s1")).Value!.Sold);

        var cleared = await repository.ChangeState("s1", false);

        Assert.True(cleared.IsSuccess);
        Assert.False((await repository.Get("s1")).Value!.Sold);

        Assert.True(await repository.SaveRange(
        [
            Mark("s1", "046", "s1", 1, "RETIRED", Now.AddDays(-1), sold: true)
        ]));

        Assert.True((await repository.Get("s1")).Value!.Sold);

        Assert.True(await repository.SaveRange(
        [
            Mark("s2", "046", "s2", 2, GisMtMarkFilter.IntroducedStatus, Now.AddDays(-1), sold: false)
        ]));

        Assert.False((await repository.Get("s2")).Value!.Sold);
    }

    [Fact]
    public async Task Продажа_меняется_по_sGTIN()
    {
        var repository = Repository();
        var mark = Mark("ignored", "046", "s1", 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(1));
        mark.Id = "";
        mark.SGtin = "s1";

        Assert.True(await repository.Save(mark));

        var changed = await repository.ChangeState("s1", true);

        Assert.True(changed.IsSuccess);
        Assert.True(changed.Value.Sold);
        Assert.Equal("s1", (await repository.Get("s1")).Value!.Id);
    }

    private static GisMtMarkEntity Expired(string id, string group, int days = -1)
    {
        var mark = Mark(id, "046" + id, "s-" + id, 1, GisMtMarkFilter.IntroducedStatus, Now.AddDays(days));
        mark.ProductGroup = group;
        return mark;
    }

    private static GisMtMarkEntity Fresh(string id, string group)
    {
        var mark = Expired(id, group, days: 1);
        return mark;
    }

    private static GisMtMarkEntity Sold(string id, string group)
    {
        var mark = Expired(id, group);
        mark.Sold = true;
        return mark;
    }

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "fmu-marks-" + Guid.NewGuid().ToString("N") + ".db");

    private static SqliteGisMtMarkRepository Repository() =>
        new(TempPath(), NullLogger<SqliteGisMtMarkRepository>.Instance);

    private static GisMtMarkEntity Mark(
        string id,
        string gtin,
        string sgtin,
        int hours,
        string status,
        DateTime? expire,
        string inn = "7701",
        bool sold = false,
        DateTime? loadedAt = null) =>
        new()
        {
            Id = id,
            Gtin = gtin,
            SGtin = sgtin,
            Cis = "cis-" + id,
            Status = status,
            ExpireDate = expire,
            Sold = sold,
            OrganisationInn = inn,
            ProductGroup = "milk",
            InfoLoadedAt = loadedAt ?? new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(hours)
        };
}
