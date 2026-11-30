using CSharpFunctionalExtensions;
using Domain.GisMt.Entity;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Хранение входящих документов ГИС МТ в CouchDB.
/// </summary>
public interface IGisMtDocumentRepository
{
    /// <summary>
    /// Документ по номеру. Выключенная база и сбой чтения — ошибка, отсутствие номера — пустое значение.
    /// </summary>
    Task<Result<GisMtDocumentEntity?>> Get(string id);

    /// <summary>
    /// Проверяет, был ли документ уже загружен.
    /// </summary>
    Task<bool> Exists(string id);

    /// <summary>
    /// Сохраняет факт загрузки документа.
    /// </summary>
    Task<bool> Save(GisMtDocumentEntity entity);

    /// <summary>
    /// Страница документов организации для экрана «Документы».
    /// Ошибка чтения не подменяется пустым списком.
    /// </summary>
    Task<Result<List<GisMtDocumentEntity>>> Search(string organisationInn, string status, DateTime? before, int pageSize);
}
