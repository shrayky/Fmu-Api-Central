using Domain.Attributes;
using Domain.Entitys.Organization;
using Domain.Entitys.Organization.Interfaces;
using Domain.GisMt;
using Microsoft.Extensions.DependencyInjection;

namespace Application.GisMt.Services;

/// <summary>
/// Справочник отборов раздела «ГИС МТ»: фирмы, у которых есть что показать, и их товарные группы.
/// Список собирается на сервере: общий каталог организаций отдаёт фирмы без интеграции и режется
/// размером страницы, а отбор должен показывать ровно те фирмы, по которым есть документы и остатки.
/// Доступные пользователю организации ограничиваются здесь же, когда появится разделение по пользователям.
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtFilterService(IOrganizationRepository organizations)
{
    public async Task<List<GisMtFilterOrganization>> Filters()
    {
        var all = await organizations.All();

        return all
            .Where(Configured)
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

    /// <summary>
    /// Работа с ГИС МТ включена или уже была: у выключенной фирмы остаются загруженные документы и остатки,
    /// и отбор обязан показывать их с названием фирмы, а не с голым ИНН.
    /// </summary>
    private static bool Configured(OrganizationEntity organization) =>
        (organization.TrueApiIntegrationSettings?.Enable ?? false)
        || (organization.GisMtProductGroups?.Count ?? 0) > 0;
}
