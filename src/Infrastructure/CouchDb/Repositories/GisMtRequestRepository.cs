using CSharpFunctionalExtensions;
using CouchDb.Dto;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace CouchDb.Repositories;

/// <summary>
/// Репозиторий журнала вызовов True API.
/// </summary>
public class GisMtRequestRepository : BaseCouchDbRepository<GisMtRequestEntity>, IGisMtRequestRepository
{
    private const int CleanupBatch = 1000;

    public GisMtRequestRepository(IServiceProvider services) : base(
        services.GetRequiredService<Context>().GisMtRequests, services)
    {
    }

    public async Task<Result> Add(GisMtRequestEntity request)
    {
        if (!_appState.DbState())
            return Result.Failure(DatabaseUnavailable);

        if (string.IsNullOrEmpty(request.Id))
            request.Id = Guid.NewGuid().ToString("N");

        return await CreateAsync(request)
            ? Result.Success()
            : Result.Failure("Не удалось записать вызов в журнал ГИС МТ");
    }

    public async Task<Result<GisMtRowsPage<GisMtRequestEntity>>> Page(GisMtRequestQuery query)
    {
        if (!_appState.DbState())
            return Result.Failure<GisMtRowsPage<GisMtRequestEntity>>(DatabaseUnavailable);

        var skip = Math.Max(0, query.Skip);
        var limit = Math.Max(1, query.Limit);

        // На строку больше лимита: по ней видно, есть ли следующая страница.
        var result = await ExecuteMangoQueryAsync(GisMtRequestListQuery.Page(query));
        if (result.IsFailure)
            return Result.Failure<GisMtRowsPage<GisMtRequestEntity>>(result.Error);

        var rows = result.Value.Take(limit).ToList();

        return Result.Success(new GisMtRowsPage<GisMtRequestEntity>
        {
            Rows = rows,
            Skip = skip,
            HasMore = result.Value.Count > limit
        });
    }

    public async Task<Result<GisMtRequestEntity?>> Get(string id)
    {
        if (!_appState.DbState())
            return Result.Failure<GisMtRequestEntity?>(DatabaseUnavailable);

        var entity = await GetByIdAsync(id);
        return Result.Success(entity);
    }

    public async Task<Result> DeleteExpired(
        DateTimeOffset now,
        TimeSpan successRetention,
        TimeSpan failureRetention)
    {
        if (!_appState.DbState())
            return Result.Failure(DatabaseUnavailable);

        var successes = await Expired(completed: true, now, successRetention);
        if (successes.IsFailure)
            return Result.Failure(successes.Error);

        var failures = await Expired(completed: false, now, failureRetention);
        if (failures.IsFailure)
            return Result.Failure(failures.Error);

        foreach (var request in successes.Value.Concat(failures.Value))
            await DeleteAsync(request.Id);

        return Result.Success();
    }

    private async Task<Result<List<GisMtRequestEntity>>> Expired(
        bool completed,
        DateTimeOffset now,
        TimeSpan retention)
    {
        var createdBefore = now - retention;

        var query = new
        {
            selector = new
            {
                data = new
                {
                    completed,
                    createdAt = new Dictionary<string, object> { ["$lt"] = createdBefore.ToUnixTimeSeconds() }
                }
            },
            limit = CleanupBatch
        };

        return await ExecuteMangoQueryAsync(query);
    }
}
