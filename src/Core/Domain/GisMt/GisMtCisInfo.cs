using Domain.GisMt.Entity;

namespace Domain.GisMt;

/// <summary>
/// Сведения о коде идентификации из ответов True API: cises/info и cises/search.
/// </summary>
public sealed class GisMtCisInfo
{
    public string Cis { get; init; } = string.Empty;

    public string RequestedCis { get; init; } = string.Empty;

    public string Sgtin { get; init; } = string.Empty;

    public string Gtin { get; init; } = string.Empty;

    public string OwnerInn { get; init; } = string.Empty;

    public string OwnerName { get; init; } = string.Empty;

    public string ProducerInn { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    /// <summary>
    /// Тип упаковки из `cises/info`: `UNIT` — штучная марка, остальные значения — упаковка,
    /// которая раскрывается во вложения. Пусто — тип неизвестен.
    /// </summary>
    public string PackageType { get; init; } = string.Empty;

    public string ProductGroup { get; init; } = string.Empty;

    public int ProductGroupId { get; init; }

    public DateTime? ExpireDate { get; init; }

    public bool MarkWithdraw { get; init; }

    /// <summary>
    /// Код ещё в обороте по данным Честного знака: статус `INTRODUCED` и нет выбытия от невладельца.
    /// Пустой статус не даёт права считать код выбывшим — такой ответ Честный знак не подтвердил.
    /// </summary>
    public bool InCirculation =>
        !MarkWithdraw
        && (string.IsNullOrWhiteSpace(Status)
            || string.Equals(Status.Trim(), GisMtMarkFilter.IntroducedStatus, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Собирает марку остатка из сведений о коде: id — sGTIN, иначе сам код.
/// </summary>
public static class GisMtMarkFactory
{
    private static readonly HashSet<string> SoldStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "RETIRED",
        "WRITTEN_OFF"
    };

    public static GisMtMarkEntity FromCisInfo(
        GisMtCisInfo info,
        string organisationInn,
        string sourceDocumentId,
        DateTime loadedAtUtc)
    {
        var cis = !string.IsNullOrWhiteSpace(info.Cis) ? info.Cis : info.RequestedCis;
        var sgtin = info.Sgtin;

        return new GisMtMarkEntity
        {
            Id = !string.IsNullOrWhiteSpace(sgtin) ? sgtin : cis,
            SGtin = sgtin,
            Cis = cis,
            Gtin = info.Gtin,
            OwnerInn = info.OwnerInn,
            OwnerName = info.OwnerName,
            ProducerInn = info.ProducerInn,
            Status = info.Status,
            Sold = IsSold(info),
            ExpireDate = info.ExpireDate,
            ProductGroup = info.ProductGroup,
            ProductGroupId = info.ProductGroupId,
            IsTracking = false,
            SourceDocumentId = sourceDocumentId,
            OrganisationInn = organisationInn,
            InfoLoadedAt = loadedAtUtc
        };
    }

    public static bool IsSold(GisMtCisInfo info) =>
        info.MarkWithdraw
        || (!string.IsNullOrWhiteSpace(info.Status) && SoldStatuses.Contains(info.Status));
}
