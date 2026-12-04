using Domain.Entitys.Instance;

namespace Domain.Entitys.Instance.Dto;

/// <summary>
/// Те же отборы, что у страницы мониторинга, но по уже прочитанным инстансам.
/// Список групп в запрос CouchDB не кладётся: драйвер не переводит Contains.
/// </summary>
public static class InstanceListMatch
{
    public static bool Fits(InstanceEntity instance, InstanceListFilter filter)
    {
        if (!string.IsNullOrEmpty(filter.Name) &&
            instance.Name.Contains(filter.Name, StringComparison.OrdinalIgnoreCase) == false)
            return false;

        if (!string.IsNullOrEmpty(filter.LocalModuleVersion) &&
            !instance.LocalModules.Any(module => module.Version == filter.LocalModuleVersion))
            return false;

        if (!string.IsNullOrEmpty(filter.TsPiotVersion) &&
            !instance.TsPiots.Any(piot => piot.Version == filter.TsPiotVersion))
            return false;

        if (filter.TsPiotLicense.HasValue)
        {
            var limit = LicenseLimit(filter.TsPiotLicense.Value);
            if (!instance.TsPiots.Any(piot =>
                    piot.LicenseActiveTillTimeStamp != null &&
                    piot.LicenseActiveTillTimeStamp <= limit))
                return false;
        }

        if (filter.UpdatedBefore.HasValue && instance.UpdatedAt >= filter.UpdatedBefore.Value.Date)
            return false;

        return true;
    }

    private static int LicenseLimit(DateTime licenseDate) =>
        (int)new DateTimeOffset(licenseDate.Date.AddDays(1).AddSeconds(-1)).ToUnixTimeSeconds();
}
