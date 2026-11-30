using Domain.GisMt;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Sqlite.GisMt;

namespace Sqlite.Tests;

/// <summary>
/// Каталог GTIN лежит в том же файле, что и остатки. Уже сохранённый код не перезаписывается.
/// </summary>
public class SqliteGtinCatalogRepositoryTests
{
    [Fact]
    public async Task Уже_сохранённый_код_не_перезаписывается()
    {
        var repository = Repository();
        Assert.True(await repository.AddRange(
        [
            Row("0461", "Молоко", "milk", 8),
            Row("", "Без кода", "milk", 8)
        ]));
        Assert.True(await repository.AddRange(
        [
            Row("0461", "Другое имя", "water", 12),
            Row("0462", "Кефир", "milk", 8)
        ]));

        var existing = await repository.Existing(["0461", "0462", "0463"]);
        var found = await repository.Find(["0461"]);

        Assert.Equal(["0461", "0462"], existing.Value.OrderBy(code => code).ToArray());
        Assert.Equal("Молоко", found.Value.Single().Name);
        Assert.Equal("milk", found.Value.Single().ProductGroup);
    }

    /// <summary>
    /// Пустая таблица — пустой успех: этих кодов в каталоге нет, и это не ошибка.
    /// </summary>
    [Fact]
    public async Task Пустая_таблица_даёт_пустой_успех()
    {
        var repository = Repository();

        var existing = await repository.Existing(["0461"]);
        var found = await repository.Find(["0461"]);

        Assert.True(existing.IsSuccess);
        Assert.Empty(existing.Value);
        Assert.True(found.IsSuccess);
        Assert.Empty(found.Value);
    }

    /// <summary>
    /// Сломанный файл остатков не выглядит пустым каталогом: оба чтения возвращают отказ с именем файла.
    /// </summary>
    [Fact]
    public async Task Ошибка_чтения_каталога_не_пустой_успех()
    {
        var path = Path.Combine(Path.GetTempPath(), "fmu-marks-" + Guid.NewGuid().ToString("N") + ".db");
        var repository = new SqliteGtinCatalogRepository(path, NullLogger<SqliteGtinCatalogRepository>.Instance);
        SqliteConnection.ClearAllPools();
        File.WriteAllBytes(path, "not-a-database"u8.ToArray());

        var existing = await repository.Existing(["0461"]);
        var found = await repository.Find(["0461"]);

        Assert.True(existing.IsFailure);
        Assert.Contains("gismt-marks.db", existing.Error);
        Assert.True(found.IsFailure);
        Assert.Contains("каталог GTIN", found.Error);
    }

    [Fact]
    public async Task Страница_каталога_идёт_по_коду_и_продолжается_смещением()
    {
        var repository = Repository();
        await repository.AddRange(
        [
            Row("0462", "Кефир", "milk", 8),
            Row("0460", "Вода", "water", 12),
            Row("0461", "Молоко", "milk", 8)
        ]);

        var first = (await repository.Search("", "milk", 0, 1)).Value;
        var second = (await repository.Search("", "milk", 1, 1)).Value;
        var byCode = (await repository.Search("461", "", 0, 50)).Value;

        Assert.Equal(["0461"], first.Rows.Select(row => row.Gtin).ToArray());
        Assert.True(first.HasMore);
        Assert.Equal(["0462"], second.Rows.Select(row => row.Gtin).ToArray());
        Assert.False(second.HasMore);
        Assert.Equal(["0461"], byCode.Rows.Select(row => row.Gtin).ToArray());
    }

    [Fact]
    public async Task Ошибка_чтения_страницы_каталога_не_пустой_успех()
    {
        var path = Path.Combine(Path.GetTempPath(), "fmu-marks-" + Guid.NewGuid().ToString("N") + ".db");
        var repository = new SqliteGtinCatalogRepository(path, NullLogger<SqliteGtinCatalogRepository>.Instance);
        SqliteConnection.ClearAllPools();
        File.WriteAllBytes(path, "not-a-database"u8.ToArray());

        var page = await repository.Search("", "", 0, 10);

        Assert.True(page.IsFailure);
        Assert.False(string.IsNullOrWhiteSpace(page.Error));
    }

    private static SqliteGtinCatalogRepository Repository()
    {
        var path = Path.Combine(Path.GetTempPath(), "fmu-marks-" + Guid.NewGuid().ToString("N") + ".db");
        return new SqliteGtinCatalogRepository(path, NullLogger<SqliteGtinCatalogRepository>.Instance);
    }

    private static GtinCatalogEntity Row(string gtin, string name, string group, int groupId) =>
        new()
        {
            Gtin = gtin,
            Name = name,
            ProductGroup = group,
            ProductGroupId = groupId
        };
}
