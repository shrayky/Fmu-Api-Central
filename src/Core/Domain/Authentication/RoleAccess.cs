using Domain.Configuration;
using Domain.Configuration.Options;
using System.Text.Json;

namespace Domain.Authentication;

/// <summary>
/// Какие разделы и изменения доступны роли.
/// </summary>
public static class RoleAccess
{
    public const string Denied = "Недостаточно прав";

    private static readonly HashSet<string> AdminOnly = new(StringComparer.Ordinal)
    {
        AppMenu.ServerSettings,
        AppMenu.CouchDb,
        AppMenu.Logs,
        AppMenu.Users,
        AppMenu.Service,
        AppMenu.Information
    };

    private static readonly HashSet<string> HiddenFromUser = new(AdminOnly, StringComparer.Ordinal)
    {
        AppMenu.SoftwareUpdates,
        AppMenu.Alerts,
        AppMenu.SettingsSchemas,
        AppMenu.InstanceGroups
    };

    private static readonly HashSet<string> SupportConfiguration = new(StringComparer.Ordinal)
    {
        ConfigurationSection.TelegramBotSettings,
        ConfigurationSection.SoftwareUpdateSettings
    };

    public static bool CanSee(string? role, string menuId)
    {
        var normalized = UserRole.Normalize(role);
        if (normalized == UserRole.Administrator)
            return true;

        if (normalized == UserRole.SupportManager)
            return !AdminOnly.Contains(menuId);

        return !HiddenFromUser.Contains(menuId);
    }

    public static bool CanChangeInstances(string? role) => UserRole.Normalize(role) != UserRole.User;

    public static bool CanChangeOrganizations(string? role) => UserRole.Normalize(role) != UserRole.User;

    public static string Home(string? role)
        => CanSee(role, AppMenu.Information) ? AppMenu.Information : AppMenu.InstanceMonitoring;

    public static IReadOnlyList<string> DeniedSections(string? role, Parameters current, Parameters incoming)
    {
        var denied = new List<string>();
        foreach (var (name, left, right) in Sections(current, incoming))
        {
            if (Json(left) == Json(right))
                continue;

            if (!CanWriteSection(role, name))
                denied.Add(name);
        }

        return denied;
    }

    public static void RestoreForbidden(string? role, Parameters current, Parameters incoming)
    {
        if (!CanWriteSection(role, ConfigurationSection.Information))
            incoming.Information = current.Information;
        if (!CanWriteSection(role, ConfigurationSection.DatabaseConnection))
            incoming.DatabaseConnection = current.DatabaseConnection;
        if (!CanWriteSection(role, ConfigurationSection.LoggerSettings))
            incoming.LoggerSettings = current.LoggerSettings;
        if (!CanWriteSection(role, ConfigurationSection.ServerSettings))
            incoming.ServerSettings = current.ServerSettings;
        if (!CanWriteSection(role, ConfigurationSection.TelegramBotSettings))
            incoming.BotSettings = current.BotSettings;
        if (!CanWriteSection(role, ConfigurationSection.SoftwareUpdateSettings))
            incoming.SoftwareUpdateSettings = current.SoftwareUpdateSettings;
        if (!CanWriteSection(role, ConfigurationSection.VetisSettings))
            incoming.VetisSettings = current.VetisSettings;
        if (!CanWriteSection(role, ConfigurationSection.EtrnSettings))
            incoming.EtrnSettings = current.EtrnSettings;
        if (!CanWriteSection(role, ConfigurationSection.DadataSettings))
            incoming.DadataSettings = current.DadataSettings;
        if (!CanWriteSection(role, ConfigurationSection.Security))
            incoming.Security = current.Security;
    }

    private static bool CanWriteSection(string? role, string section)
    {
        var normalized = UserRole.Normalize(role);
        if (normalized == UserRole.Administrator)
            return true;

        if (normalized == UserRole.SupportManager)
            return SupportConfiguration.Contains(section);

        return false;
    }

    private static string Json(object? value) => JsonSerializer.Serialize(value);

    private static IEnumerable<(string Name, object? Left, object? Right)> Sections(Parameters current, Parameters incoming)
    {
        yield return (ConfigurationSection.Information, current.Information, incoming.Information);
        yield return (ConfigurationSection.DatabaseConnection, current.DatabaseConnection, incoming.DatabaseConnection);
        yield return (ConfigurationSection.LoggerSettings, current.LoggerSettings, incoming.LoggerSettings);
        yield return (ConfigurationSection.ServerSettings, current.ServerSettings, incoming.ServerSettings);
        yield return (ConfigurationSection.TelegramBotSettings, current.BotSettings, incoming.BotSettings);
        yield return (ConfigurationSection.SoftwareUpdateSettings, current.SoftwareUpdateSettings, incoming.SoftwareUpdateSettings);
        yield return (ConfigurationSection.VetisSettings, current.VetisSettings, incoming.VetisSettings);
        yield return (ConfigurationSection.EtrnSettings, current.EtrnSettings, incoming.EtrnSettings);
        yield return (ConfigurationSection.DadataSettings, current.DadataSettings, incoming.DadataSettings);
        yield return (ConfigurationSection.Security, current.Security, incoming.Security);
    }
}

public static class ConfigurationSection
{
    public const string Information = "information";
    public const string DatabaseConnection = "databaseConnection";
    public const string LoggerSettings = "loggerSettings";
    public const string ServerSettings = "serverSettings";
    public const string TelegramBotSettings = "telegramBotSettings";
    public const string SoftwareUpdateSettings = "softwareUpdateSettings";
    public const string VetisSettings = "vetisSettings";
    public const string EtrnSettings = "etrnSettings";
    public const string DadataSettings = "dadataSettings";
    public const string Security = "security";
}
