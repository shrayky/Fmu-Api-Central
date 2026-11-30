using CSharpFunctionalExtensions;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Sqlite.GisMt;

namespace Sqlite.Tests;

/// <summary>
/// Старые марки переносятся в файл один раз и не теряют Sold.
/// </summary>
public class GisMtMarksImportTests
{
    [Fact]
    public async Task Перенос_не_снимает_Sold_и_не_дублирует_строку()
    {
        var path = TempPath();
        var repository = new SqliteGisMtMarkRepository(path, NullLogger<SqliteGisMtMarkRepository>.Instance);
        var sold = Mark("old", sold: true, status: GisMtMarkFilter.IntroducedStatus);

        await GisMtMarksImport.Copy([sold], repository);

        Assert.True((await repository.Get("old")).Value!.Sold);

        await GisMtMarksImport.Copy([sold], repository);

        Assert.Equal(1, Count(path));

        await GisMtMarksImport.Copy(
            [Mark("old", sold: false, status: GisMtMarkFilter.IntroducedStatus)],
            repository);

        Assert.True((await repository.Get("old")).Value!.Sold);
        Assert.Equal(1, Count(path));
    }

    [Fact]
    public async Task Пустой_источник_отмечает_перенос_и_второй_раз_не_читается()
    {
        var path = TempPath();
        var repository = new SqliteGisMtMarkRepository(path, NullLogger<SqliteGisMtMarkRepository>.Instance);
        var reads = 0;

        Task<Result<List<GisMtMarkEntity>>> Source(CancellationToken _)
        {
            reads++;
            return Task.FromResult(Result.Success(new List<GisMtMarkEntity>()));
        }

        Assert.True((await GisMtMarksImport.Once(Source, repository, path, CancellationToken.None)).IsSuccess);
        Assert.Equal(1, reads);
        Assert.Equal(1, Flags(path));

        Assert.True((await GisMtMarksImport.Once(Source, repository, path, CancellationToken.None)).IsSuccess);
        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task Ошибка_источника_не_отмечает_перенос()
    {
        var path = TempPath();
        var repository = new SqliteGisMtMarkRepository(path, NullLogger<SqliteGisMtMarkRepository>.Instance);

        Task<Result<List<GisMtMarkEntity>>> Source(CancellationToken _) =>
            Task.FromResult(Result.Failure<List<GisMtMarkEntity>>("CouchDB недоступна"));

        var result = await GisMtMarksImport.Once(Source, repository, path, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("CouchDB недоступна", result.Error);
        Assert.Equal(0, Flags(path));
    }

    private static int Count(string path)
    {
        using var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM marks";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static int Flags(string path)
    {
        using var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM import WHERE key = 'gismt-marks'";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "fmu-import-" + Guid.NewGuid().ToString("N") + ".db");

    private static GisMtMarkEntity Mark(string id, bool sold, string status) =>
        new()
        {
            Id = id,
            SGtin = id,
            Cis = "cis-" + id,
            Gtin = "046",
            Status = status,
            Sold = sold,
            OrganisationInn = "7701",
            ProductGroup = "milk",
            InfoLoadedAt = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)
        };
}
