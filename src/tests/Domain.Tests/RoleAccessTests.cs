using System.Security.Claims;
using Domain.Authentication;
using Domain.Configuration;
using Domain.Configuration.Options;

namespace Domain.Tests;

public class RoleAccessTests
{
    /// <summary>
    /// Пустая роль в старом документе — администратор.
    /// </summary>
    [Fact]
    public void Пустая_роль_читается_как_администратор()
    {
        Assert.Equal(UserRole.Administrator, UserRole.Normalize(null));
        Assert.Equal(UserRole.Administrator, UserRole.Normalize("  "));
        Assert.True(RoleAccess.CanSee(null, AppMenu.Users));
        Assert.True(RoleAccess.CanChangeInstances(""));
    }

    /// <summary>
    /// Неизвестная роль не получает права администратора.
    /// </summary>
    [Fact]
    public void Неизвестная_роль_читается_как_пользователь()
    {
        Assert.Equal(UserRole.User, UserRole.Normalize("boss"));
        Assert.False(RoleAccess.CanSee("boss", AppMenu.Users));
        Assert.False(RoleAccess.CanChangeInstances("boss"));
    }

    /// <summary>
    /// Новая учётка без роли — пользователь, чужое значение не сохраняется.
    /// </summary>
    [Fact]
    public void Новая_роль_по_умолчанию_пользователь()
    {
        Assert.Equal(UserRole.User, UserRole.ForCreate(null).Value);
        Assert.Equal(UserRole.SupportManager, UserRole.ForCreate(UserRole.SupportManager).Value);
        Assert.True(UserRole.ForCreate("boss").IsFailure);
    }

    /// <summary>
    /// Пустое значение при правке оставляет уже сохранённую роль.
    /// </summary>
    [Fact]
    public void Правка_без_роли_оставляет_сохранённую()
    {
        Assert.Equal(UserRole.Administrator, UserRole.ForUpdate(null, null).Value);
        Assert.Equal(UserRole.User, UserRole.ForUpdate("  ", UserRole.User).Value);
        Assert.True(UserRole.ForUpdate("boss", UserRole.User).IsFailure);
    }

    [Fact]
    public void Пользователь_не_видит_закрытые_разделы()
    {
        foreach (var id in HiddenFromUser)
            Assert.False(RoleAccess.CanSee(UserRole.User, id), id);

        Assert.True(RoleAccess.CanSee(UserRole.User, AppMenu.InstanceMonitoring));
        Assert.True(RoleAccess.CanSee(UserRole.User, AppMenu.Organizations));
        Assert.True(RoleAccess.CanSee(UserRole.User, AppMenu.GisMt));
        Assert.False(RoleAccess.CanChangeInstances(UserRole.User));
        Assert.False(RoleAccess.CanChangeOrganizations(UserRole.User));
        Assert.Equal(AppMenu.InstanceMonitoring, RoleAccess.Home(UserRole.User));
    }

    [Fact]
    public void Менеджер_поддержки_видит_записи_и_не_видит_сервер()
    {
        foreach (var id in AdminOnly)
            Assert.False(RoleAccess.CanSee(UserRole.SupportManager, id), id);

        Assert.True(RoleAccess.CanSee(UserRole.SupportManager, AppMenu.SoftwareUpdates));
        Assert.True(RoleAccess.CanSee(UserRole.SupportManager, AppMenu.Alerts));
        Assert.True(RoleAccess.CanSee(UserRole.SupportManager, AppMenu.SettingsSchemas));
        Assert.True(RoleAccess.CanSee(UserRole.SupportManager, AppMenu.InstanceGroups));
        Assert.True(RoleAccess.CanChangeInstances(UserRole.SupportManager));
        Assert.True(RoleAccess.CanChangeOrganizations(UserRole.SupportManager));
        Assert.Equal(AppMenu.InstanceMonitoring, RoleAccess.Home(UserRole.SupportManager));
    }

    [Fact]
    public void Администратор_видит_информацию()
    {
        Assert.True(RoleAccess.CanSee(UserRole.Administrator, AppMenu.Information));
        Assert.Equal(AppMenu.Information, RoleAccess.Home(UserRole.Administrator));
    }

    /// <summary>
    /// После входа claim может называться role или длинным именем роли ASP.NET.
    /// </summary>
    [Fact]
    public void Роль_читается_из_обоих_имён_claim()
    {
        var shortName = Principal(new Claim(UserRole.Claim, UserRole.User));
        var longName = Principal(new Claim(ClaimTypes.Role, UserRole.SupportManager));

        Assert.Equal(UserRole.User, UserRole.From(shortName));
        Assert.Equal(UserRole.SupportManager, UserRole.From(longName));
        Assert.Equal(UserRole.Administrator, UserRole.From(Principal()));
    }

    /// <summary>
    /// Менеджер меняет оповещения и не меняет базу. Пользователь не меняет ничего.
    /// </summary>
    [Fact]
    public void Запись_настроек_зависит_от_раздела()
    {
        var current = new Parameters();
        var alerts = new Parameters();
        alerts.BotSettings.ChatId = 7;
        Assert.Empty(RoleAccess.DeniedSections(UserRole.SupportManager, current, alerts));

        var database = new Parameters();
        database.DatabaseConnection.Enable = true;
        Assert.Contains(
            ConfigurationSection.DatabaseConnection,
            RoleAccess.DeniedSections(UserRole.SupportManager, current, database));
        Assert.Contains(
            ConfigurationSection.TelegramBotSettings,
            RoleAccess.DeniedSections(UserRole.User, current, alerts));
        Assert.Empty(RoleAccess.DeniedSections(UserRole.Administrator, current, database));
    }

    /// <summary>
    /// Нормализация площадки Ветис не должна сохраниться у роли, которой раздел закрыт.
    /// </summary>
    [Fact]
    public void Запрещённый_раздел_возвращается_из_текущих_настроек()
    {
        var current = new Parameters();
        var incoming = new Parameters
        {
            DatabaseConnection = { Enable = true },
            BotSettings = { ChatId = 3 }
        };
        incoming.VetisSettings.Endpoint = "https://api.vetrf.ru";

        RoleAccess.RestoreForbidden(UserRole.SupportManager, current, incoming);

        Assert.False(incoming.DatabaseConnection.Enable);
        Assert.Equal("", incoming.VetisSettings.Endpoint);
        Assert.Equal(3, incoming.BotSettings.ChatId);
    }

    private static ClaimsPrincipal Principal(params Claim[] claims)
        => new(new ClaimsIdentity(claims, "test"));

    private static readonly string[] AdminOnly =
    [
        AppMenu.ServerSettings,
        AppMenu.CouchDb,
        AppMenu.Logs,
        AppMenu.Users,
        AppMenu.Service,
        AppMenu.Information
    ];

    private static readonly string[] HiddenFromUser =
    [
        ..AdminOnly,
        AppMenu.SoftwareUpdates,
        AppMenu.Alerts,
        AppMenu.SettingsSchemas,
        AppMenu.InstanceGroups
    ];
}
