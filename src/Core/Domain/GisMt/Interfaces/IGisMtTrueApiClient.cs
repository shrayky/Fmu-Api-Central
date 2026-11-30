using CSharpFunctionalExtensions;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Тонкий клиент True API Честного знака: методы отдают тела ответов, разбор и журнал — в Application.
/// </summary>
public interface IGisMtTrueApiClient
{
    /// <summary>
    /// Открытые товарные группы участника: сырое тело ответа <c>participants</c> и имена групп.
    /// </summary>
    Task<Result<GisMtParticipants>> Participants(string token, string inn, CancellationToken cancellationToken = default);

    /// <summary>
    /// Список входящих документов за период: тело ответа <c>doc/list</c>.
    /// </summary>
    Task<Result<string>> DocumentList(
        string token,
        string productGroup,
        string receiverInn,
        DateTime dateFrom,
        DateTime dateTo,
        IReadOnlyCollection<string> documentTypes,
        string? did = null,
        string? orderedColumnValue = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Содержимое документа: тело ответа <c>doc/info</c>.
    /// </summary>
    Task<Result<string>> DocumentInfo(
        string token,
        string documentId,
        string productGroup,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Информация о кодах идентификации пачками по 1000: по телу ответа на каждую пачку.
    /// </summary>
    Task<Result<List<string>>> CisesInfo(
        string token,
        IReadOnlyCollection<string> cises,
        string? productGroup = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Вложения упаковок пачками по 1000: по телу ответа <c>cises/aggregated/list</c> на каждую пачку.
    /// </summary>
    Task<Result<List<string>>> AggregatedList(
        string token,
        IReadOnlyCollection<string> cises,
        string? productGroup = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Коды в обороте по товарной группе: тело ответа <c>cises/search</c>.
    /// Страницы листаются курсором из последней строки предыдущей страницы.
    /// </summary>
    Task<Result<string>> CisesSearch(
        string token,
        string productGroup,
        string status,
        int perPage = 1000,
        string? lastEmissionDate = null,
        string? sgtin = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Названия товаров по GTIN: тело ответа <c>product/info</c>.
    /// </summary>
    Task<Result<string>> ProductInfo(
        string token,
        IReadOnlyCollection<string> gtins,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Создаёт акт списания в личном кабинете и возвращает идентификатор документа.
    /// </summary>
    Task<Result<string>> CreateReceipt(
        string token,
        string productGroup,
        string productDocument,
        string signature,
        CancellationToken cancellationToken = default);
}
