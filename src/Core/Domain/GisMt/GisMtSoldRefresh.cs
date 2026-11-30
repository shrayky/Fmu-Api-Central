namespace Domain.GisMt;

/// <summary>
/// Свежие сведения по списанной марке после cises/info.
/// Пометка снимается только здесь: обычная запись остатка при повторном INTRODUCED её сохраняет,
/// иначе проход сразу после отправки акта вернул бы код в следующий документ.
/// </summary>
public sealed class GisMtSoldRefresh
{
    public string Id { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public DateTime? ExpireDate { get; init; }

    public DateTime InfoLoadedAt { get; init; }

    public bool ClearSold { get; init; }
}
