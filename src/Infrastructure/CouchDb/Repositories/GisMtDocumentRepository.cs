using CSharpFunctionalExtensions;
using Domain.GisMt.Entity;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CouchDb.Repositories;

/// <summary>
/// Репозиторий входящих документов ГИС МТ.
/// </summary>
public class GisMtDocumentRepository : BaseCouchDbRepository<GisMtDocumentEntity>, IGisMtDocumentRepository
{
    public GisMtDocumentRepository(IServiceProvider services) : base(
        services.GetRequiredService<Context>().GisMtDocuments, services)
    {
    }

    public async Task<Result<GisMtDocumentEntity?>> Get(string id)
    {
        if (!_appState.DbState())
            return Result.Failure<GisMtDocumentEntity?>(DatabaseUnavailable);

        try
        {
            return Result.Success(await GetByIdAsync(id));
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Не удалось прочитать документ {Id}", id);
            return Result.Failure<GisMtDocumentEntity?>($"Ошибка чтения документа ГИС МТ {id}: {ex.Message}");
        }
    }

    /// <summary>
    /// Проверяет, был ли документ уже загружен.
    /// </summary>
    public async Task<bool> Exists(string id)
    {
        if (!_appState.DbState())
            return false;

        var entity = await GetByIdAsync(id);
        return entity != null && !string.IsNullOrEmpty(entity.Id);
    }

    /// <summary>
    /// Сохраняет факт загрузки документа.
    /// </summary>
    public async Task<bool> Save(GisMtDocumentEntity entity)
    {
        if (!_appState.DbState())
            return false;

        if (string.IsNullOrEmpty(entity.Id))
            entity.Id = entity.Number;

        var existing = await GetByIdAsync(entity.Id);
        if (existing == null)
            return await CreateAsync(entity);

        return await UpdateAsync(entity.Id, entity);
    }

    /// <summary>
    /// Страница документов организации для экрана «Документы».
    /// </summary>
    public Task<Result<List<GisMtDocumentEntity>>> Search(
        string organisationInn,
        string status,
        DateTime? before,
        int pageSize)
    {
        if (!_appState.DbState())
            return Task.FromResult(Result.Failure<List<GisMtDocumentEntity>>(DatabaseUnavailable));

        return MangoWindow.Read(
            before,
            pageSize,
            limit => ExecuteMangoQueryAsync(GisMtDocumentQuery.Search(organisationInn, status, before, limit)),
            document => document.LoadedAt);
    }
}
