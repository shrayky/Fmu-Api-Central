using CSharpFunctionalExtensions;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Сайт Честного знака (bff-elk): список и добавление МОД. True API места осуществления деятельности не создаёт.
/// </summary>
public interface ICrptManufactureClient
{
    /// <summary>
    /// Страница списка МОД. Номер страницы с нуля: без него сайт отдаёт первую и признак last.
    /// </summary>
    Task<Result<string>> Search(string token, int productGroupId, int page, CancellationToken cancellationToken = default);

    /// <summary>
    /// Карточка адреса по ФИАС. Добавление без этого запроса сайт не принимает.
    /// </summary>
    Task<Result<string>> Address(string token, string fiasId, CancellationToken cancellationToken = default);

    Task<Result<string>> Add(string token, int productGroupId, string fiasId, CancellationToken cancellationToken = default);
}
