using CSharpFunctionalExtensions;
using Domain.GisMt.Entity;

namespace Domain.GisMt;

/// <summary>
/// Карточка УПД: ошибка чтения и отсутствие номера — разные ответы.
/// </summary>
public static class GisMtDocumentCard
{
    public static bool IsMissing(Result<GisMtDocumentEntity?> loaded) =>
        loaded.IsSuccess && loaded.Value is null;

    public static string? ReadError(Result<GisMtDocumentEntity?> loaded) =>
        loaded.IsFailure ? loaded.Error : null;
}
