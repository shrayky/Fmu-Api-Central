using Domain.Configuration.Constants;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shared.FilesFolders;
using Sqlite.GisMt;

namespace Sqlite;

/// <summary>
/// Локальная база остатков и каталога GTIN. Файл лежит рядом с config.json, отдельно от CouchDB.
/// </summary>
public static class SqliteRegistration
{
    public static IServiceCollection AddGisMtMarks(this IServiceCollection services)
    {
        services.AddScoped<IGisMtMarkRepository>(provider =>
            new SqliteGisMtMarkRepository(DatabasePath(), provider.GetRequiredService<ILogger<SqliteGisMtMarkRepository>>()));
        services.AddScoped<IGtinCatalogRepository>(provider =>
            new SqliteGtinCatalogRepository(DatabasePath(), provider.GetRequiredService<ILogger<SqliteGtinCatalogRepository>>()));
        services.AddScoped<IGisMtMarksTransfer>(provider =>
            new GisMtMarksTransfer(
                provider.GetRequiredService<IGisMtLegacyMarkSource>(),
                provider.GetRequiredService<IGisMtMarkRepository>(),
                DatabasePath()));

        return services;
    }

    private static string DatabasePath()
    {
        var folder = Folders.CommonApplicationDataFolder(ApplicationInformation.Manufacture, ApplicationInformation.Name);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, "gismt-marks.db");
    }
}
