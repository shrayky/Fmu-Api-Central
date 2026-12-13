using CSharpFunctionalExtensions;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Акты списания просроченных марок: черновики, отправляемые коды и выборка для экрана.
/// </summary>
public interface IGisMtReceiptRepository
{
    Task<bool> Save(GisMtReceiptEntity receipt);

    /// <summary>
    /// Акт по идентификатору: строки и статус для карточки документа.
    /// </summary>
    Task<Result<GisMtReceiptEntity?>> Get(string id);

    Task<Result<List<GisMtReceiptEntity>>> Drafts(string organisationInn);

    /// <summary>
    /// Акты в статусе «отправляется»: отправка могла прерваться остановкой процесса.
    /// </summary>
    Task<Result<List<GisMtReceiptEntity>>> Sending(string organisationInn);

    /// <summary>
    /// Страница отправленных актов окна опроса: по ним проверяется статус обработки в ГИС МТ
    /// и, после отказа, возвращаются марки. Ошибка чтения не подменяется пустым списком.
    /// </summary>
    Task<Result<GisMtReceiptPendingPage>> PendingStatuses(
        string organisationInn,
        DateTime createdAfter,
        string? bookmark,
        int limit);

    /// <summary>
    /// Коды актов в статусе «черновик» и «отправляется».
    /// Списание резервирует только «отправляется»: черновик пересобирается.
    /// Ошибка чтения не подменяется пустым списком.
    /// </summary>
    Task<Result<List<string>>> ActiveCises(string organisationInn);

    Task<Result<List<GisMtReceiptEntity>>> Search(string organisationInn, string status, DateTime? before, int pageSize);

    /// <summary>
    /// Отправленные акты, у которых статус ГИС МТ ещё не окончательный. Фильтр статуса
    /// применяется после чтения, поэтому страницы листаются закладкой до pageSize актов.
    /// </summary>
    Task<Result<List<GisMtReceiptEntity>>> SearchAwaitingGisMt(
        string organisationInn,
        DateTime? before,
        int pageSize);
}
