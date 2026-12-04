using Domain.Attributes;
using Domain.Authentication;
using Domain.Entitys.Organization.Interfaces;

namespace Application.Organization.Services;

/// <summary>
/// ИНН, которые текущая учётка может видеть в документах.
/// Пустой ИНН запроса при заполненном списке — это выбранные фирмы, а не вся база.
/// </summary>
[AutoRegisterService]
public sealed class VisibleOrganizations
{
    private readonly ICurrentVisibility _visibility;
    private readonly IOrganizationRepository _organizations;

    public VisibleOrganizations(ICurrentVisibility visibility, IOrganizationRepository organizations)
    {
        _visibility = visibility;
        _organizations = organizations;
    }

    public async Task<OrganizationWindow> Inns(string? requestedInn)
    {
        var scope = await _visibility.Current();
        if (scope.AllOrganizations)
            return OrganizationWindow.Open;

        var allowed = (await _organizations.All())
            .Where(item => scope.AllowsOrganization(item.Id) && !string.IsNullOrWhiteSpace(item.Inn))
            .Select(item => item.Inn.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (string.IsNullOrWhiteSpace(requestedInn))
            return OrganizationWindow.Only(allowed);

        var inn = requestedInn.Trim();
        return allowed.Contains(inn, StringComparer.Ordinal)
            ? OrganizationWindow.Only([inn])
            : OrganizationWindow.Empty;
    }

    public async Task<bool> AllowsInn(string? inn)
    {
        var scope = await _visibility.Current();
        if (scope.AllOrganizations)
            return true;

        if (string.IsNullOrWhiteSpace(inn))
            return false;

        var window = await Inns(inn);
        return !window.None;
    }
}
