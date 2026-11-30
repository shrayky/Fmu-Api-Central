using CSharpFunctionalExtensions;

namespace Domain.GisMt.Interfaces;

/// <summary>
/// Отсоединённая подпись тела акта списания сертификатом организации.
/// </summary>
public interface IGisMtReceiptSigner
{
    Task<Result<string>> Sign(
        string certificate,
        string password,
        string body,
        CancellationToken cancellationToken = default);
}
