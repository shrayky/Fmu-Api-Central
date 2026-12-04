using System.Globalization;
using CSharpFunctionalExtensions;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Domain.GisMt.Interfaces;
using Domain.GisMt.Models;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Sqlite.GisMt;

/// <summary>
/// Остатки ГИС МТ в локальном SQLite. Отборы страницы стоят в WHERE:
/// CouchDB не считает второй диапазон вместе с сортировкой по дате загрузки.
/// </summary>
public sealed class SqliteGisMtMarkRepository : IGisMtMarkRepository
{
    private const char CursorSeparator = '\u001f';

    /// <summary>
    /// Кодов в одном IN: акт бывает на десять тысяч строк, а предел числа параметров запроса ниже.
    /// </summary>
    private const int Batch = 500;

    private readonly string _path;
    private readonly ILogger<SqliteGisMtMarkRepository> _logger;

    public SqliteGisMtMarkRepository(string path, ILogger<SqliteGisMtMarkRepository> logger)
    {
        _path = path;
        _logger = logger;
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        using var connection = Open();
        GisMtSqliteSchema.Ensure(connection);
    }

    public Task<Result<GisMtMarkEntity?>> Get(string id)
    {
        try
        {
            using var connection = Open();
            return Task.FromResult(Result.Success<GisMtMarkEntity?>(Find(connection, id)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось прочитать марку {Id}", id);
            return Task.FromResult(Result.Failure<GisMtMarkEntity?>($"Не удалось прочитать марку {id}"));
        }
    }

    public Task<bool> Save(GisMtMarkEntity entity)
    {
        try
        {
            AssignId(entity);
            using var connection = Open();
            Upsert(connection, null, entity);
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Марка {Id} не сохранена", entity.Id);
            return Task.FromResult(false);
        }
    }

    public Task<bool> SaveRange(IEnumerable<GisMtMarkEntity> entities)
    {
        var list = entities.ToList();
        if (list.Count == 0)
            return Task.FromResult(true);

        try
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            foreach (var entity in list)
            {
                AssignId(entity);
                Upsert(connection, transaction, entity);
            }

            transaction.Commit();
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Пакетная запись марок не удалась: {Count}", list.Count);
            return Task.FromResult(false);
        }
    }

    public Task<Result<GisMtMarkEntity>> ChangeState(string sGtin, bool sold)
    {
        try
        {
            using var connection = Open();
            var mark = Find(connection, sGtin);
            if (mark == null)
                return Task.FromResult(Result.Failure<GisMtMarkEntity>($"Марка {sGtin} не найдена в остатках ГИС МТ"));

            mark.Sold = sold;
            using var command = connection.CreateCommand();
            // Повторный INTRODUCED в Upsert эту пометку не снимает.
            command.CommandText = "UPDATE marks SET sold = @sold WHERE id = @id";
            command.Parameters.AddWithValue("@sold", sold ? 1 : 0);
            command.Parameters.AddWithValue("@id", mark.Id);
            command.ExecuteNonQuery();
            return Task.FromResult(Result.Success(mark));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось обновить марку {Id}", sGtin);
            return Task.FromResult(Result.Failure<GisMtMarkEntity>($"Не удалось обновить марку {sGtin} в остатках ГИС МТ"));
        }
    }

    public Task<Result<List<GisMtMarkEntity>>> SoldIntroduced(string organisationInn)
    {
        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT {Columns}
                FROM marks
                WHERE organisation_inn = @inn
                  AND sold = 1
                  AND status = 'INTRODUCED' COLLATE NOCASE
                """;
            command.Parameters.AddWithValue("@inn", organisationInn ?? string.Empty);
            return Task.FromResult(Result.Success(ReadAll(command)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось прочитать списанные марки в обороте");
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>("Не удалось прочитать списанные марки в обороте"));
        }
    }

    public Task<Result<int>> RefreshSold(IEnumerable<GisMtSoldRefresh> rows)
    {
        try
        {
            var list = rows
                .Where(row => !string.IsNullOrWhiteSpace(row.Id))
                .ToList();

            if (list.Count == 0)
                return Task.FromResult(Result.Success(0));

            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            var cleared = 0;

            foreach (var row in list)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                // Upsert при повторном INTRODUCED пометку оставляет: снимает её только эта сверка.
                command.CommandText = """
                    UPDATE marks SET
                        status = @status,
                        expire_date = @expireDate,
                        info_loaded_at = @infoLoadedAt,
                        sold = CASE WHEN @clear = 1 THEN 0 ELSE sold END
                    WHERE id = @id AND sold = 1
                    """;
                command.Parameters.AddWithValue("@id", row.Id);
                command.Parameters.AddWithValue("@status", row.Status ?? string.Empty);
                command.Parameters.AddWithValue("@expireDate", row.ExpireDate.HasValue ? Format(row.ExpireDate.Value) : DBNull.Value);
                command.Parameters.AddWithValue("@infoLoadedAt", Format(row.InfoLoadedAt));
                command.Parameters.AddWithValue("@clear", row.ClearSold ? 1 : 0);

                if (command.ExecuteNonQuery() > 0 && row.ClearSold)
                    cleared++;
            }

            transaction.Commit();
            return Task.FromResult(Result.Success(cleared));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось сверить списанные марки");
            return Task.FromResult(Result.Failure<int>("Не удалось сверить списанные марки"));
        }
    }

    public Task<Result<List<GisMtMarkEntity>>> UnsoldIntroduced(string organisationInn, string productGroup)
    {
        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT {Columns}
                FROM marks
                WHERE organisation_inn = @inn
                  AND product_group = @group COLLATE NOCASE
                  AND sold = 0
                  AND status = 'INTRODUCED' COLLATE NOCASE
                """;
            command.Parameters.AddWithValue("@inn", organisationInn ?? string.Empty);
            command.Parameters.AddWithValue("@group", productGroup ?? string.Empty);
            return Task.FromResult(Result.Success(ReadAll(command)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось прочитать непроданные марки в обороте");
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>("Не удалось прочитать непроданные марки в обороте"));
        }
    }

    public Task<Result<int>> RefreshStatus(IEnumerable<GisMtSoldRefresh> rows)
    {
        try
        {
            var list = rows
                .Where(row => !string.IsNullOrWhiteSpace(row.Id))
                .ToList();

            if (list.Count == 0)
                return Task.FromResult(Result.Success(0));

            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            var changed = 0;

            foreach (var row in list)
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                // Пометку не трогаем: её ставит только отправка акта.
                command.CommandText = """
                    UPDATE marks SET
                        status = @status,
                        expire_date = @expireDate,
                        info_loaded_at = @infoLoadedAt
                    WHERE id = @id AND sold = 0 AND status = 'INTRODUCED' COLLATE NOCASE
                    """;
                command.Parameters.AddWithValue("@id", row.Id);
                command.Parameters.AddWithValue("@status", row.Status ?? string.Empty);
                command.Parameters.AddWithValue("@expireDate", row.ExpireDate.HasValue ? Format(row.ExpireDate.Value) : DBNull.Value);
                command.Parameters.AddWithValue("@infoLoadedAt", Format(row.InfoLoadedAt));

                var introduced = string.Equals(
                    (row.Status ?? string.Empty).Trim(),
                    "INTRODUCED",
                    StringComparison.OrdinalIgnoreCase);

                if (command.ExecuteNonQuery() > 0 && !introduced)
                    changed++;
            }

            transaction.Commit();
            return Task.FromResult(Result.Success(changed));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось дочитать марки вне загрузки");
            return Task.FromResult(Result.Failure<int>("Не удалось дочитать марки вне загрузки"));
        }
    }

    public Task<Result<Dictionary<string, DateTime>>> Expiries(IEnumerable<string> cises)
    {
        try
        {
            var codes = cises
                .Where(cis => !string.IsNullOrWhiteSpace(cis))
                .Select(cis => cis.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var expiries = new Dictionary<string, DateTime>(StringComparer.Ordinal);

            using var connection = Open();
            for (var skip = 0; skip < codes.Count; skip += Batch)
            {
                using var command = connection.CreateCommand();
                var names = new List<string>();
                for (var index = 0; index < Math.Min(Batch, codes.Count - skip); index++)
                {
                    var name = "@c" + index;
                    names.Add(name);
                    command.Parameters.AddWithValue(name, codes[skip + index]);
                }

                command.CommandText = $"""
                    SELECT cis, expire_date
                    FROM marks
                    WHERE cis IN ({string.Join(", ", names)})
                      AND expire_date IS NOT NULL
                    """;

                using var reader = command.ExecuteReader();
                while (reader.Read())
                    expiries[reader.GetString(0)] = Parse(reader.GetString(1));
            }

            return Task.FromResult(Result.Success(expiries));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось прочитать сроки годности марок");
            return Task.FromResult(Result.Failure<Dictionary<string, DateTime>>(
                "Не удалось прочитать сроки годности марок (gismt-marks.db)"));
        }
    }

    public Task<Result<HashSet<string>>> AvailableCises(IEnumerable<string> cises)
    {
        try
        {
            var codes = cises
                .Where(cis => !string.IsNullOrWhiteSpace(cis))
                .Select(cis => cis.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var available = new HashSet<string>(StringComparer.Ordinal);

            using var connection = Open();
            for (var skip = 0; skip < codes.Count; skip += Batch)
            {
                using var command = connection.CreateCommand();
                var names = new List<string>();
                for (var index = 0; index < Math.Min(Batch, codes.Count - skip); index++)
                {
                    var name = "@c" + index;
                    names.Add(name);
                    command.Parameters.AddWithValue(name, codes[skip + index]);
                }

                command.CommandText = $"""
                    SELECT cis
                    FROM marks
                    WHERE cis IN ({string.Join(", ", names)})
                      AND sold = 0
                      AND status = 'INTRODUCED' COLLATE NOCASE
                    """;

                using var reader = command.ExecuteReader();
                while (reader.Read())
                    available.Add(reader.GetString(0));
            }

            return Task.FromResult(Result.Success(available));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось прочитать доступность марок");
            return Task.FromResult(Result.Failure<HashSet<string>>(
                "Не удалось прочитать остатки марок (gismt-marks.db)"));
        }
    }

    public Task<Result<List<GisMtMarkEntity>>> ExpiredReport(
        string organisationInn,
        string productGroup,
        DateTime utcNow)
    {
        try
        {
            var inn = (organisationInn ?? "").Trim();
            var group = (productGroup ?? "").Trim();
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT {ReportColumns}
                FROM marks m
                LEFT JOIN catalog c ON c.gtin = m.gtin
                WHERE {ExpiredFilter(inn, group)}
                ORDER BY m.organisation_inn, m.product_group, m.expire_date, m.id
                """;
            BindExpired(command, inn, group, utcNow);
            return Task.FromResult(Result.Success(ReadAll(command)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось собрать отчёт просрочки");
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>("Не удалось собрать отчёт просрочки"));
        }
    }

    public Task<Result<List<GisMtExpiredTotal>>> ExpiredTotals(
        string organisationInn,
        string productGroup,
        DateTime utcNow)
    {
        try
        {
            var inn = (organisationInn ?? "").Trim();
            var group = (productGroup ?? "").Trim();
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT m.organisation_inn, m.product_group, COUNT(*)
                FROM marks m
                WHERE {ExpiredFilter(inn, group)}
                GROUP BY m.organisation_inn, m.product_group
                ORDER BY m.organisation_inn, m.product_group
                """;
            BindExpired(command, inn, group, utcNow);

            var totals = new List<GisMtExpiredTotal>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                totals.Add(new GisMtExpiredTotal
                {
                    OrganisationInn = reader.IsDBNull(0) ? "" : reader.GetString(0),
                    ProductGroup = reader.IsDBNull(1) ? "" : reader.GetString(1),
                    Count = Convert.ToInt32(reader.GetValue(2))
                });
            }

            return Task.FromResult(Result.Success(totals));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось собрать итоги просрочки");
            return Task.FromResult(Result.Failure<List<GisMtExpiredTotal>>("Не удалось собрать отчёт просрочки"));
        }
    }

    public Task<Result<GisMtExpiredSlice>> ExpiredReportPage(
        string organisationInn,
        string productGroup,
        int skip,
        int limit,
        DateTime utcNow)
    {
        var inn = (organisationInn ?? "").Trim();
        var group = (productGroup ?? "").Trim();
        if (inn.Length == 0 || group.Length == 0)
            return Task.FromResult(Result.Failure<GisMtExpiredSlice>(
                "Страница отчёта открывается по одной организации и товарной группе"));

        try
        {
            var size = Math.Clamp(limit, 1, 50);
            var offset = Math.Max(0, skip);
            using var connection = Open();
            using var count = connection.CreateCommand();
            count.CommandText = $"""
                SELECT COUNT(*)
                FROM marks m
                WHERE {ExpiredFilter(inn, group)}
                """;
            BindExpired(count, inn, group, utcNow);
            var total = Convert.ToInt32(count.ExecuteScalar());

            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT {ReportColumns}
                FROM marks m
                LEFT JOIN catalog c ON c.gtin = m.gtin
                WHERE {ExpiredFilter(inn, group)}
                ORDER BY m.expire_date, COALESCE(NULLIF(TRIM(m.sgtin), ''), m.cis), m.id
                LIMIT @limit OFFSET @skip
                """;
            BindExpired(command, inn, group, utcNow);
            command.Parameters.AddWithValue("@limit", size);
            command.Parameters.AddWithValue("@skip", offset);

            return Task.FromResult(Result.Success(new GisMtExpiredSlice
            {
                Rows = ReadAll(command),
                Total = total
            }));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось прочитать страницу отчёта просрочки");
            return Task.FromResult(Result.Failure<GisMtExpiredSlice>("Не удалось собрать отчёт просрочки"));
        }
    }

    public Task<Result<List<GisMtMarkEntity>>> ExpiredReportGroup(
        string organisationInn,
        string productGroup,
        DateTime utcNow)
    {
        var inn = (organisationInn ?? "").Trim();
        var group = (productGroup ?? "").Trim();
        if (inn.Length == 0 || group.Length == 0)
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>(
                "Файл отчёта строится по одной организации и товарной группе"));

        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT {ReportColumns}
                FROM marks m
                LEFT JOIN catalog c ON c.gtin = m.gtin
                WHERE {ExpiredFilter(inn, group)}
                ORDER BY m.expire_date, COALESCE(NULLIF(TRIM(m.sgtin), ''), m.cis), m.id
                """;
            BindExpired(command, inn, group, utcNow);
            return Task.FromResult(Result.Success(ReadAll(command)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось прочитать группу отчёта просрочки");
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>("Не удалось собрать отчёт просрочки"));
        }
    }

    private static string ExpiredFilter(string inn, string group)
    {
        var where = new List<string>
        {
            "m.sold = 0",
            "m.status = 'INTRODUCED' COLLATE NOCASE",
            "m.expire_date IS NOT NULL",
            "m.expire_date < @now"
        };

        if (inn.Length > 0)
            where.Add("m.organisation_inn = @inn");
        if (group.Length > 0)
            where.Add("m.product_group = @group");

        return string.Join(" AND ", where);
    }

    private static void BindExpired(SqliteCommand command, string inn, string group, DateTime utcNow)
    {
        command.Parameters.AddWithValue("@inn", inn);
        command.Parameters.AddWithValue("@group", group);
        command.Parameters.AddWithValue("@now", Format(utcNow));
    }

    public Task<Result<List<GisMtMarkEntity>>> ExpiredUnsold(
        string organisationInn,
        DateTime utcNow,
        int limit,
        DateTime? afterExpire = null,
        string? afterId = null)
    {
        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT {Columns}
                FROM marks
                WHERE organisation_inn = @inn
                  AND sold = 0
                  AND status = 'INTRODUCED' COLLATE NOCASE
                  AND expire_date IS NOT NULL
                  AND expire_date < @now
                  AND (
                    @afterId IS NULL
                    OR expire_date > @afterExpire
                    OR (expire_date = @afterExpire AND id > @afterId)
                  )
                ORDER BY expire_date, id
                LIMIT @limit
                """;
            command.Parameters.AddWithValue("@inn", organisationInn ?? "");
            command.Parameters.AddWithValue("@now", Format(utcNow));
            command.Parameters.AddWithValue("@afterId", (object?)afterId ?? DBNull.Value);
            command.Parameters.AddWithValue("@afterExpire", afterExpire.HasValue ? Format(afterExpire.Value) : DBNull.Value);
            command.Parameters.AddWithValue("@limit", Math.Max(1, limit));
            return Task.FromResult(Result.Success(ReadAll(command)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось отобрать марки для списания");
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>("Не удалось отобрать марки для списания"));
        }
    }

    public Task<Result<List<GisMtMarkEntity>>> GetExpiredForCleanup(string organisationInn, DateTime olderThanUtc, int limit)
    {
        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT {Columns}
                FROM marks
                WHERE organisation_inn = @inn
                  AND info_loaded_at < @older
                  AND (
                    sold = 1
                    OR (expire_date IS NOT NULL AND expire_date < @now)
                  )
                ORDER BY info_loaded_at, id
                LIMIT @limit
                """;
            command.Parameters.AddWithValue("@inn", organisationInn ?? "");
            command.Parameters.AddWithValue("@older", Format(olderThanUtc));
            command.Parameters.AddWithValue("@now", Format(DateTime.UtcNow));
            command.Parameters.AddWithValue("@limit", Math.Max(1, limit));
            return Task.FromResult(Result.Success(ReadAll(command)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось отобрать марки для очистки");
            return Task.FromResult(Result.Failure<List<GisMtMarkEntity>>("Не удалось отобрать марки для очистки"));
        }
    }

    public Task<bool> Delete(string id)
    {
        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM marks WHERE id = @id";
            command.Parameters.AddWithValue("@id", id);
            command.ExecuteNonQuery();
            return Task.FromResult(true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Марка {Id} не удалена", id);
            return Task.FromResult(false);
        }
    }

    public Task<Result<GisMtMarkSearchResult>> Search(string searchTerm, int page, int pageSize, string? productGroup = null)
    {
        try
        {
            var size = Math.Max(1, pageSize);
            var current = Math.Max(1, page);
            var term = (searchTerm ?? "").Trim();
            var group = (productGroup ?? "").Trim();
            var where = new List<string>();
            if (group.Length > 0)
                where.Add("product_group = @group");
            if (term.Length > 0)
                where.Add("(sgtin LIKE @like ESCAPE '\\' OR cis LIKE @like ESCAPE '\\')");

            var filter = where.Count == 0 ? "" : "WHERE " + string.Join(" AND ", where);
            using var connection = Open();
            using var count = connection.CreateCommand();
            count.CommandText = $"SELECT COUNT(*) FROM marks {filter}";
            BindSearch(count, term, group);
            var total = Convert.ToInt32(count.ExecuteScalar(), CultureInfo.InvariantCulture);

            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT {Columns}
                FROM marks
                {filter}
                ORDER BY info_loaded_at DESC, id DESC
                LIMIT @limit OFFSET @offset
                """;
            BindSearch(command, term, group);
            command.Parameters.AddWithValue("@limit", size);
            command.Parameters.AddWithValue("@offset", (current - 1) * size);

            return Task.FromResult(Result.Success(new GisMtMarkSearchResult
            {
                Marks = ReadAll(command),
                Count = total,
                CurrentPage = current,
                PageSize = size,
                TotalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)size),
                SearchTerm = term
            }));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ошибка поиска остатков");
            return Task.FromResult(Result.Failure<GisMtMarkSearchResult>("Ошибка запроса к БД"));
        }
    }

    public Task<Result<GisMtRowsPage<GisMtMarkEntity>>> List(
        string organisationInn,
        string productGroup,
        string search,
        string? bookmark,
        int limit,
        string? expired,
        string? introduced,
        DateTime utcNow,
        IReadOnlyCollection<string>? organisationInns = null)
    {
        try
        {
            var size = Math.Max(1, limit);
            var where = new List<string> { "(m.gtin <> '' OR m.sgtin <> '')" };
            var inn = (organisationInn ?? "").Trim();
            var inns = (organisationInns ?? [])
                .Select(value => (value ?? "").Trim())
                .Where(value => value.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            var group = (productGroup ?? "").Trim();
            var code = (search ?? "").Trim();
            if (inns.Count > 0)
                where.Add($"m.organisation_inn IN ({string.Join(", ", inns.Select((_, index) => "@inn" + index))})");
            else if (inn.Length > 0)
                where.Add("m.organisation_inn = @inn");
            if (group.Length > 0)
                where.Add("m.product_group = @group");
            if (code.Length > 0)
                where.Add("(m.sgtin = @code OR m.cis = @code)");

            var expiredFlag = Flag(expired);
            if (expiredFlag == "yes")
                where.Add("m.expire_date IS NOT NULL AND m.expire_date < @now");
            else if (expiredFlag == "no")
                where.Add("(m.expire_date IS NULL OR m.expire_date >= @now)");

            var introducedFlag = Flag(introduced);
            if (introducedFlag == "yes")
                where.Add("m.status = 'INTRODUCED' COLLATE NOCASE");
            else if (introducedFlag == "no")
                where.Add("m.status <> 'INTRODUCED' COLLATE NOCASE");

            if (TryCursor(bookmark, out var cursorAt, out var cursorId))
                where.Add("(m.info_loaded_at < @cursorAt OR (m.info_loaded_at = @cursorAt AND m.id < @cursorId))");

            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                SELECT {JoinedColumns}
                FROM marks m
                LEFT JOIN catalog c ON c.gtin = m.gtin
                WHERE {string.Join(" AND ", where)}
                ORDER BY m.info_loaded_at DESC, m.id DESC
                LIMIT @limit
                """;
            command.Parameters.AddWithValue("@inn", inn);
            for (var index = 0; index < inns.Count; index++)
                command.Parameters.AddWithValue("@inn" + index, inns[index]);
            command.Parameters.AddWithValue("@group", group);
            command.Parameters.AddWithValue("@code", code);
            command.Parameters.AddWithValue("@now", Format(utcNow));
            command.Parameters.AddWithValue("@cursorAt", cursorAt);
            command.Parameters.AddWithValue("@cursorId", cursorId);
            command.Parameters.AddWithValue("@limit", size + 1);

            var rows = ReadAll(command);
            var hasMore = rows.Count > size;
            if (hasMore)
                rows.RemoveAt(rows.Count - 1);

            var last = rows.Count == 0 ? null : rows[^1];
            return Task.FromResult(Result.Success(new GisMtRowsPage<GisMtMarkEntity>
            {
                Rows = rows,
                Bookmark = last == null ? bookmark ?? "" : Cursor(Format(last.InfoLoadedAt), last.Id),
                HasMore = hasMore
            }));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Ошибка чтения страницы остатков");
            return Task.FromResult(Result.Failure<GisMtRowsPage<GisMtMarkEntity>>("Ошибка чтения страницы остатков"));
        }
    }

    private const string Columns = """
        id, sgtin, cis, gtin, owner_inn, producer_inn, status, sold,
        expire_date, product_group, product_group_id, is_tracking, source_document_id,
        organisation_inn, info_loaded_at
        """;

    private const string ReportColumns = """
        m.id, m.sgtin, m.cis, m.gtin, m.owner_inn, m.producer_inn, m.status, m.sold,
        m.expire_date, m.product_group, m.product_group_id, m.is_tracking, m.source_document_id,
        m.organisation_inn, m.info_loaded_at,
        CASE WHEN c.name IS NULL OR TRIM(c.name) = '' THEN '' ELSE c.name END
        """;

    private const string JoinedColumns = """
        m.id, m.sgtin, m.cis, m.gtin, m.owner_inn, m.producer_inn, m.status, m.sold,
        m.expire_date, m.product_group, m.product_group_id, m.is_tracking, m.source_document_id,
        m.organisation_inn, m.info_loaded_at,
        CASE WHEN c.name IS NULL OR TRIM(c.name) = '' THEN m.gtin ELSE c.name END
        """;

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection($"Data Source={_path}");
        connection.Open();
        return connection;
    }

    private static void AssignId(GisMtMarkEntity entity)
    {
        if (string.IsNullOrEmpty(entity.Id))
            entity.Id = !string.IsNullOrEmpty(entity.SGtin) ? entity.SGtin : entity.Cis;
    }

    private static void Upsert(SqliteConnection connection, SqliteTransaction? transaction, GisMtMarkEntity entity)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO marks (
                id, sgtin, cis, gtin, owner_inn, producer_inn, status, sold,
                expire_date, product_group, product_group_id, is_tracking, source_document_id,
                organisation_inn, info_loaded_at)
            VALUES (
                @id, @sgtin, @cis, @gtin, @ownerInn, @producerInn, @status, @sold,
                @expireDate, @productGroup, @productGroupId, @isTracking, @sourceDocumentId,
                @organisationInn, @infoLoadedAt)
            ON CONFLICT(id) DO UPDATE SET
                sgtin = excluded.sgtin,
                cis = excluded.cis,
                gtin = excluded.gtin,
                owner_inn = excluded.owner_inn,
                producer_inn = excluded.producer_inn,
                status = excluded.status,
                sold = CASE
                    WHEN marks.sold = 1
                     AND excluded.status = 'INTRODUCED' COLLATE NOCASE
                     AND excluded.sold = 0
                    THEN 1
                    ELSE excluded.sold
                END,
                expire_date = excluded.expire_date,
                product_group = excluded.product_group,
                product_group_id = excluded.product_group_id,
                is_tracking = excluded.is_tracking,
                source_document_id = excluded.source_document_id,
                organisation_inn = excluded.organisation_inn,
                info_loaded_at = excluded.info_loaded_at
            """;
        command.Parameters.AddWithValue("@id", entity.Id);
        command.Parameters.AddWithValue("@sgtin", entity.SGtin ?? "");
        command.Parameters.AddWithValue("@cis", entity.Cis ?? "");
        command.Parameters.AddWithValue("@gtin", entity.Gtin ?? "");
        command.Parameters.AddWithValue("@ownerInn", entity.OwnerInn ?? "");
        command.Parameters.AddWithValue("@producerInn", entity.ProducerInn ?? "");
        command.Parameters.AddWithValue("@status", entity.Status ?? "");
        command.Parameters.AddWithValue("@sold", entity.Sold ? 1 : 0);
        command.Parameters.AddWithValue("@expireDate", entity.ExpireDate.HasValue ? Format(entity.ExpireDate.Value) : DBNull.Value);
        command.Parameters.AddWithValue("@productGroup", entity.ProductGroup ?? "");
        command.Parameters.AddWithValue("@productGroupId", entity.ProductGroupId);
        command.Parameters.AddWithValue("@isTracking", entity.IsTracking ? 1 : 0);
        command.Parameters.AddWithValue("@sourceDocumentId", entity.SourceDocumentId ?? "");
        command.Parameters.AddWithValue("@organisationInn", entity.OrganisationInn ?? "");
        command.Parameters.AddWithValue("@infoLoadedAt", Format(entity.InfoLoadedAt));
        command.ExecuteNonQuery();
    }

    private static GisMtMarkEntity? Find(SqliteConnection connection, string id)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM marks WHERE id = @id";
        command.Parameters.AddWithValue("@id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    private static List<GisMtMarkEntity> ReadAll(SqliteCommand command)
    {
        var rows = new List<GisMtMarkEntity>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            rows.Add(Read(reader));

        return rows;
    }

    private static GisMtMarkEntity Read(SqliteDataReader reader) =>
        new()
        {
            Id = reader.GetString(0),
            SGtin = reader.GetString(1),
            Cis = reader.GetString(2),
            Gtin = reader.GetString(3),
            ProductName = reader.FieldCount > 15 && !reader.IsDBNull(15) ? reader.GetString(15) : "",
            OwnerInn = reader.GetString(4),
            ProducerInn = reader.GetString(5),
            Status = reader.GetString(6),
            Sold = reader.GetInt64(7) != 0,
            ExpireDate = reader.IsDBNull(8) ? null : Parse(reader.GetString(8)),
            ProductGroup = reader.GetString(9),
            ProductGroupId = reader.GetInt32(10),
            IsTracking = reader.GetInt64(11) != 0,
            SourceDocumentId = reader.GetString(12),
            OrganisationInn = reader.GetString(13),
            InfoLoadedAt = Parse(reader.GetString(14))
        };

    private static void BindSearch(SqliteCommand command, string term, string group)
    {
        command.Parameters.AddWithValue("@group", group);
        command.Parameters.AddWithValue("@like", "%" + term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%");
    }

    private static string Flag(string? value)
    {
        var flag = (value ?? "").Trim().ToLowerInvariant();
        return flag is "yes" or "no" ? flag : "all";
    }

    private static string Cursor(string loadedAt, string id) => loadedAt + CursorSeparator + id;

    private static bool TryCursor(string? bookmark, out string loadedAt, out string id)
    {
        loadedAt = "";
        id = "";
        if (string.IsNullOrEmpty(bookmark))
            return false;

        var split = bookmark.IndexOf(CursorSeparator);
        if (split <= 0 || split >= bookmark.Length - 1)
            return false;

        loadedAt = bookmark[..split];
        id = bookmark[(split + 1)..];
        return true;
    }

    private static string Format(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Local => value.ToUniversalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            _ => value
        };

        return utc.ToString("o", CultureInfo.InvariantCulture);
    }

    private static DateTime Parse(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
