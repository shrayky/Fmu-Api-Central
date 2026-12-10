using Domain.Attributes;
using Domain.Authentication;
using Domain.Entitys.Organization.Interfaces;
using Domain.GisMt;
using Microsoft.Extensions.DependencyInjection;

namespace Application.GisMt.Services;

/// <summary>
/// Справочник отборов раздела «ГИС МТ»: все доступные учётке фирмы и их товарные группы.
/// Фирма остаётся в отборе после выключения интеграции: загруженные документы и остатки никуда не деваются,
/// и по ним нужно фильтровать. Список организаций учётки применяется здесь: пустой ИНН запроса иначе
/// читает все фирмы.
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtFilterService(IOrganizationRepository organizations, ICurrentVisibility? visibility = null)
{
    private readonly ICurrentVisibility _visibility = visibility ?? UnrestrictedVisibility.Instance;

    public async Task<List<GisMtFilterOrganization>> Filters()
    {
        var scope = await _visibility.Current();
        var all = await organizations.All();

        return all
            .Where(organization => scope.AllowsOrganization(organization.Id))
            // Пустой ИНН не отличает одну организацию от другой: отбор по нему выбрал бы сразу все такие фирмы.
            .Where(organization => !string.IsNullOrWhiteSpace(organization.Inn))
            .Select(organization => new GisMtFilterOrganization
            {
                Inn = organization.Inn,
                Name = organization.Name,
                ProductGroups = organization.GisMtProductGroups ?? []
            })
            .ToList();
    }
}
