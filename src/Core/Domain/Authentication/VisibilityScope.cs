namespace Domain.Authentication;

/// <summary>
/// Списки видимости одной учётки. Пустой список не скрывает записи:
/// старый документ без поля и незаполненная таблица оставляют полный доступ.
/// </summary>
public sealed class VisibilityScope
{
    private readonly HashSet<string>? _organizations;
    private readonly HashSet<string>? _groups;

    public static VisibilityScope Unrestricted { get; } = new(null, null);

    private VisibilityScope(HashSet<string>? organizations, HashSet<string>? groups)
    {
        _organizations = organizations;
        _groups = groups;
    }

    public bool AllOrganizations => _organizations is null;

    public bool AllGroups => _groups is null;

    public IReadOnlyCollection<string> OrganizationIds => _organizations ?? [];

    public IReadOnlyCollection<string> GroupIds => _groups ?? [];

    public static VisibilityScope From(IEnumerable<string>? organizationIds, IEnumerable<string>? groupIds) =>
        new(Normalize(organizationIds), Normalize(groupIds));

    public bool AllowsOrganization(string? id) =>
        AllOrganizations || (!string.IsNullOrWhiteSpace(id) && _organizations!.Contains(id.Trim()));

    public bool AllowsGroup(string? groupId)
    {
        if (AllGroups)
            return true;

        if (string.IsNullOrWhiteSpace(groupId))
            return false;

        return _groups!.Contains(groupId.Trim());
    }

    public OrganizationWindow Organizations(string? requestedId)
    {
        if (AllOrganizations)
            return OrganizationWindow.Open;

        if (string.IsNullOrWhiteSpace(requestedId))
            return OrganizationWindow.Only(OrganizationIds);

        var id = requestedId.Trim();
        return AllowsOrganization(id) ? OrganizationWindow.Only([id]) : OrganizationWindow.Empty;
    }

    private static HashSet<string>? Normalize(IEnumerable<string>? ids)
    {
        if (ids is null)
            return null;

        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!string.IsNullOrWhiteSpace(id))
                set.Add(id.Trim());
        }

        return set.Count == 0 ? null : set;
    }
}

/// <summary>
/// Отбор одного запроса: без ограничения, ровно эти идентификаторы или пустой ответ.
/// </summary>
public sealed class OrganizationWindow
{
    private OrganizationWindow(bool unrestricted, IReadOnlyList<string> ids)
    {
        Unrestricted = unrestricted;
        Ids = ids;
    }

    public bool Unrestricted { get; }

    public IReadOnlyList<string> Ids { get; }

    public bool None => !Unrestricted && Ids.Count == 0;

    public static OrganizationWindow Open { get; } = new(true, []);

    public static OrganizationWindow Empty { get; } = new(false, []);

    public static OrganizationWindow Only(IEnumerable<string> ids)
    {
        var list = ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return list.Count == 0 ? Empty : new OrganizationWindow(false, list);
    }
}
