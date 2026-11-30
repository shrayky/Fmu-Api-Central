using CSharpFunctionalExtensions;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Sqlite.GisMt;

/// <summary>
/// Каталог GTIN в файле остатков. Сохранённый код не перезаписывается.
/// </summary>
public sealed class SqliteGtinCatalogRepository : IGtinCatalogRepository
{
    /// <summary>
    /// Ошибка чтения не выглядит пустым каталогом: экран остатков и загрузка различают отказ и «кодов нет».
    /// </summary>
    private const string ReadError = "Не удалось прочитать каталог GTIN (gismt-marks.db)";

    /// <summary>
    /// Кодов в одном IN: остатки организации приносят десятки тысяч кодов, а предел параметров запроса ниже.
    /// </summary>
    private const int Batch = 500;

    private readonly string _path;
    private readonly ILogger<SqliteGtinCatalogRepository> _logger;

    public SqliteGtinCatalogRepository(string path, ILogger<SqliteGtinCatalogRepository> logger)
    {
        _path = path;
        _logger = logger;
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        using var connection = Open();
        GisMtSqliteSchema.Ensure(connection);
    }

    public Task<Result<List<string>>> Existing(IEnumerable<string> gtins)
    {
        try
        {
            return Task.FromResult(Result.Success(Read(gtins).Select(row => row.Gtin).ToList()));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось прочитать каталог GTIN");
            return Task.FromResult(Result.Failure<List<string>>(ReadError));
        }
    }

    public Task<bool> AddRange(IEnumerable<GtinCatalogEntity> entities)
    {
        try
        {
            var rows = entities
                .Where(row => !string.IsNullOrWhiteSpace(row.Gtin))
                .ToList();
            if (rows.Count == 0)
                return Task.FromResult(true);

            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            foreach (var row in rows)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT OR IGNORE INTO catalog (gtin, name, product_group, product_group_id)
                    VALUES (@gtin, @name, @group, @groupId)
                    """;
                command.Parameters.AddWithValue("@gtin", row.Gtin.Trim());
                command.Parameters.AddWithValue("@name", (row.Name ?? "").Trim());
                command.Parameters.AddWithValue("@group", row.ProductGroup ?? "");
                command.Parameters.AddWithValue("@groupId", row.ProductGroupId);
                command.ExecuteNonQuery();
            }

            transaction.Commit();
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось записать каталог GTIN");
            return Task.FromResult(false);
        }
    }

    public Task<Result<List<GtinCatalogEntity>>> Find(IEnumerable<string> gtins)
    {
        try
        {
            return Task.FromResult(Result.Success(Read(gtins)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось найти строки каталога GTIN");
            return Task.FromResult(Result.Failure<List<GtinCatalogEntity>>(ReadError));
        }
    }

    public Task<Result<GisMtRowsPage<GtinCatalogEntity>>> Search(string gtin, string productGroup, int skip, int limit)
    {
        var page = new GisMtRowsPage<GtinCatalogEntity> { Skip = Math.Max(0, skip) };
        try
        {
            var size = Math.Max(1, limit);
            var where = new List<string>();
            var code = (gtin ?? "").Trim();
            var group = (productGroup ?? "").Trim();
            if (group.Length > 0)
                where.Add("product_group = @group");
            if (code.Length > 0)
                where.Add("gtin LIKE @like ESCAPE '\\'");

            var filter = where.Count == 0 ? "" : "WHERE " + string.Join(" AND ", where);
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT gtin, name, product_group, product_group_id
                FROM catalog
                {filter}
                ORDER BY gtin
                LIMIT @limit OFFSET @skip
                """;
            command.Parameters.AddWithValue("@group", group);
            command.Parameters.AddWithValue("@like", "%" + EscapeLike(code) + "%");
            command.Parameters.AddWithValue("@limit", size + 1);
            command.Parameters.AddWithValue("@skip", page.Skip);

            var rows = ReadAll(command);
            page.HasMore = rows.Count > size;
            if (page.HasMore)
                rows.RemoveAt(rows.Count - 1);
            page.Rows = rows;
            return Task.FromResult(Result.Success(page));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ошибка страницы каталога GTIN");
            return Task.FromResult(Result.Failure<GisMtRowsPage<GtinCatalogEntity>>("Ошибка страницы каталога GTIN"));
        }
    }

    private List<GtinCatalogEntity> Read(IEnumerable<string> gtins)
    {
        var codes = gtins
            .Where(gtin => !string.IsNullOrWhiteSpace(gtin))
            .Select(gtin => gtin.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (codes.Count == 0)
            return [];

        using var connection = Open();
        var rows = new List<GtinCatalogEntity>();

        for (var skip = 0; skip < codes.Count; skip += Batch)
        {
            using var command = connection.CreateCommand();
            var names = new List<string>();
            for (var index = 0; index < Math.Min(Batch, codes.Count - skip); index++)
            {
                var name = "@g" + index;
                names.Add(name);
                command.Parameters.AddWithValue(name, codes[skip + index]);
            }

            command.CommandText = $"""
                SELECT gtin, name, product_group, product_group_id
                FROM catalog
                WHERE gtin IN ({string.Join(", ", names)})
                """;

            rows.AddRange(ReadAll(command));
        }

        return rows;
    }

    private static List<GtinCatalogEntity> ReadAll(SqliteCommand command)
    {
        var rows = new List<GtinCatalogEntity>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var gtin = reader.GetString(0);
            rows.Add(new GtinCatalogEntity
            {
                Id = gtin,
                Gtin = gtin,
                Name = reader.GetString(1),
                ProductGroup = reader.GetString(2),
                ProductGroupId = reader.GetInt32(3)
            });
        }

        return rows;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection($"Data Source={_path}");
        connection.Open();
        return connection;
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
