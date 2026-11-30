using CouchDb.DatabaseScheme;
using Domain.Attributes;
using Domain.Configuration.Interfaces;
using Domain.Database.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CouchDb.Services;

[AutoRegisterService(ServiceLifetime.Scoped)]
public class CouchDbHealthService : IDbHealthService
{
    private readonly Context _dbContext;
    private readonly IParametersService _parametersService;
    private readonly ILogger<CouchDbHealthService> _logger;
    private readonly IDbStatusService _dbStatusService;

    public CouchDbHealthService(
        Context dbContext,
        IParametersService parametersService,
        ILogger<CouchDbHealthService> logger,
        IDbStatusService dbStatusService)
    {
        _dbContext = dbContext;
        _parametersService = parametersService;
        _logger = logger;
        _dbStatusService = dbStatusService;
    }

    public async Task<bool> IsDatabaseEnabled()
    {
        var configuration = await _parametersService.Current();
        return configuration.DatabaseConnection.Enable;
    }

    public async Task<bool> IsDatabaseAccessible(string databaseName)
    {
        try
        {
            var info = databaseName switch
            {
                DatabaseNames.Users => await _dbContext.Users.GetInfoAsync(),
                DatabaseNames.Instance => await _dbContext.FmuApiInstances.GetInfoAsync(),
                DatabaseNames.SoftwareUpdateFiles => await _dbContext.SoftwareUpdateFiles.GetInfoAsync(),
                DatabaseNames.GisMtDocuments => await _dbContext.GisMtDocuments.GetInfoAsync(),
                DatabaseNames.VetisIncoming => await _dbContext.VetisIncoming.GetInfoAsync(),
                DatabaseNames.VetisApplications => await _dbContext.VetisApplications.GetInfoAsync(),
                DatabaseNames.GisMtReceipts => await _dbContext.GisMtReceipts.GetInfoAsync(),
                DatabaseNames.GisMtRequests => await _dbContext.GisMtRequests.GetInfoAsync(),
                _ => throw new ArgumentException($"Неизвестная база данных: {databaseName}")
            };

            return info != null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "База данных {DatabaseName} недоступна", databaseName);
            return false;
        }
    }

    public async Task<Dictionary<string, bool>> GetAllDatabasesStatus()
    {
        var databases = DatabaseNames.All();
        var status = new Dictionary<string, bool>();

        foreach (var dbName in databases)
        {
            status[dbName] = await IsDatabaseAccessible(dbName);
        }

        return status;
    }

    public async Task<bool> IsConnectionHealthy()
    {
        var configuration = await _parametersService.Current();
        if (!configuration.DatabaseConnection.Enable)
            return false;

        var address = configuration.DatabaseConnection.NetAddress;
        if (string.IsNullOrWhiteSpace(address))
            return false;

        return await _dbStatusService.CheckAvailability(address);
    }
}
