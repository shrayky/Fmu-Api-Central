using Microsoft.Data.Sqlite;

namespace Sqlite.GisMt;

/// <summary>
/// Файл остатков и каталога GTIN. Каталог в той же базе, чтобы страница остатков соединяла название одним запросом.
/// </summary>
internal static class GisMtSqliteSchema
{
    public static void Ensure(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS marks (
                id TEXT PRIMARY KEY,
                sgtin TEXT NOT NULL,
                cis TEXT NOT NULL,
                gtin TEXT NOT NULL,
                owner_inn TEXT NOT NULL,
                producer_inn TEXT NOT NULL,
                status TEXT NOT NULL,
                sold INTEGER NOT NULL,
                expire_date TEXT NULL,
                product_group TEXT NOT NULL,
                product_group_id INTEGER NOT NULL,
                is_tracking INTEGER NOT NULL,
                source_document_id TEXT NOT NULL,
                organisation_inn TEXT NOT NULL,
                info_loaded_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS import (
                "key" TEXT PRIMARY KEY
            );
            CREATE TABLE IF NOT EXISTS catalog (
                gtin TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                product_group TEXT NOT NULL,
                product_group_id INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS catalog_group_gtin_idx ON catalog (product_group, gtin);
            CREATE INDEX IF NOT EXISTS marks_page_idx
                ON marks (organisation_inn, product_group, info_loaded_at DESC, id DESC);
            CREATE INDEX IF NOT EXISTS marks_inn_loaded_idx
                ON marks (organisation_inn, info_loaded_at DESC, id DESC);
            CREATE INDEX IF NOT EXISTS marks_loaded_idx ON marks (info_loaded_at, id);
            CREATE INDEX IF NOT EXISTS marks_sgtin_idx ON marks (sgtin);
            CREATE INDEX IF NOT EXISTS marks_cis_idx ON marks (cis);
            CREATE INDEX IF NOT EXISTS marks_write_off_idx
                ON marks (organisation_inn, sold, status, expire_date);
            """;
        command.ExecuteNonQuery();
        DropOwnerName(connection);
    }

    /// <summary>
    /// Имя владельца раньше писалось в строку марки и нигде не читалось.
    /// </summary>
    private static void DropOwnerName(SqliteConnection connection)
    {
        using var check = connection.CreateCommand();
        check.CommandText = "SELECT 1 FROM pragma_table_info('marks') WHERE name = 'owner_name'";
        if (check.ExecuteScalar() is null)
            return;

        using var drop = connection.CreateCommand();
        drop.CommandText = "ALTER TABLE marks DROP COLUMN owner_name";
        drop.ExecuteNonQuery();
    }
}
