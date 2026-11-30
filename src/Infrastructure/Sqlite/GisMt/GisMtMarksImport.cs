using CSharpFunctionalExtensions;
using Domain.GisMt.Entity;
using Domain.GisMt.Interfaces;
using Microsoft.Data.Sqlite;

namespace Sqlite.GisMt;

/// <summary>
/// Однократный перенос старых марок CouchDB в файл gismt-marks.db.
/// Повторный INTRODUCED не снимает Sold: запись идёт через SaveRange.
/// Пустой источник тоже отмечается, иначе каждый старт снова читал бы CouchDB.
/// </summary>
public static class GisMtMarksImport
{
    public const string Key = "gismt-marks";

    public static Task<bool> Copy(IEnumerable<GisMtMarkEntity> rows, IGisMtMarkRepository sqlite) =>
        sqlite.SaveRange(rows);

    public static async Task<Result> Once(
        Func<CancellationToken, Task<Result<List<GisMtMarkEntity>>>> read,
        IGisMtMarkRepository sqlite,
        string path,
        CancellationToken cancellationToken)
    {
        if (Completed(path))
            return Result.Success();

        var rows = await read(cancellationToken);
        if (rows.IsFailure)
            return Result.Failure(rows.Error);

        if (!await Copy(rows.Value, sqlite))
            return Result.Failure("Не удалось записать марки ГИС МТ");

        Complete(path);
        return Result.Success();
    }

    private static bool Completed(string path)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = """SELECT 1 FROM import WHERE "key" = @key""";
        command.Parameters.AddWithValue("@key", Key);
        return command.ExecuteScalar() is not null;
    }

    private static void Complete(string path)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = """INSERT INTO import ("key") VALUES (@key)""";
        command.Parameters.AddWithValue("@key", Key);
        command.ExecuteNonQuery();
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        GisMtSqliteSchema.Ensure(connection);
        return connection;
    }
}
