using CSharpFunctionalExtensions;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Журнал вызовов True API: запись, отбор для экрана и удаление по сроку хранения.
/// </summary>
public interface IGisMtRequestRepository
{
    Task<Result> Add(GisMtRequestEntity request);

    Task<Result<GisMtRowsPage<GisMtRequestEntity>>> Page(GisMtRequestQuery query);

    Task<Result<GisMtRequestEntity?>> Get(string id);

    Task<Result> DeleteExpired(DateTimeOffset now, TimeSpan successRetention, TimeSpan failureRetention);
}
