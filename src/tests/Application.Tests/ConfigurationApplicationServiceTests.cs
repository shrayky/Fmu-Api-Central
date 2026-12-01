using System.Text;
using Application.Configuration.Services;
using CSharpFunctionalExtensions;
using Domain.Authentication;
using Domain.Configuration;
using Domain.Configuration.Interfaces;
using Domain.Dto.Responces;
using Domain.Entitys.Organization;
using Domain.Entitys.Organization.Interfaces;
using Domain.TrueApiIntegration;
using Domain.Vetis;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public class ConfigurationApplicationServiceTests
{
    /// <summary>
    /// POST настроек не может сбросить passwordConfigured.
    /// </summary>
    [Fact]
    public async Task Update_сохраняет_passwordConfigured()
    {
        var parameters = new FakeParametersService
        {
            CurrentValue = new Parameters()
        };
        parameters.CurrentValue.Security.PasswordConfigured = true;
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);

        var json = """{"security":{"passwordConfigured":false},"databaseConnection":{"enable":false},"loggerSettings":{},"serverSettings":{}}""";
        var ok = await sut.Update(json);

        Assert.True(ok.IsSuccess);
        Assert.True(parameters.CurrentValue.Security.PasswordConfigured);
    }

    /// <summary>
    /// Флаг старого агентского API можно выключить из настроек.
    /// </summary>
    [Fact]
    public async Task Update_принимает_allowLegacyAgentApi()
    {
        var parameters = new FakeParametersService
        {
            CurrentValue = new Parameters()
        };
        parameters.CurrentValue.Security.AllowLegacyAgentApi = true;
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);

        var json = """{"security":{"allowLegacyAgentApi":false},"databaseConnection":{"enable":false},"loggerSettings":{},"serverSettings":{}}""";
        var ok = await sut.Update(json);

        Assert.True(ok.IsSuccess);
        Assert.False(parameters.CurrentValue.Security.AllowLegacyAgentApi);
    }

    /// <summary>
    /// GET отдаёт маску, кэш Parameters остаётся с настоящими секретами.
    /// </summary>
    [Fact]
    public async Task Current_маскирует_пароль_и_botToken()
    {
        var parameters = new FakeParametersService
        {
            CurrentValue = new Parameters()
        };
        parameters.CurrentValue.DatabaseConnection.Password = "couch-secret";
        parameters.CurrentValue.BotSettings.BotToken = "telegram-secret";
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);

        var json = await sut.Current();

        Assert.DoesNotContain("couch-secret", json);
        Assert.DoesNotContain("telegram-secret", json);
        Assert.Contains("\"password\": \"***\"", json);
        Assert.Contains("\"botToken\": \"***\"", json);
        Assert.Equal("couch-secret", parameters.CurrentValue.DatabaseConnection.Password);
        Assert.Equal("telegram-secret", parameters.CurrentValue.BotSettings.BotToken);
    }

    /// <summary>
    /// POST с маской не затирает текущие секреты.
    /// </summary>
    [Fact]
    public async Task Update_не_затирает_секреты_если_маска()
    {
        var parameters = new FakeParametersService
        {
            CurrentValue = new Parameters()
        };
        parameters.CurrentValue.DatabaseConnection.Password = "couch-secret";
        parameters.CurrentValue.BotSettings.BotToken = "telegram-secret";
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);

        var json = """{"databaseConnection":{"password":"***"},"telegramBotSettings":{"botToken":"***"}}""";
        var ok = await sut.Update(json);

        Assert.True(ok.IsSuccess);
        Assert.Equal("couch-secret", parameters.CurrentValue.DatabaseConnection.Password);
        Assert.Equal("telegram-secret", parameters.CurrentValue.BotSettings.BotToken);
    }

    /// <summary>
    /// Явная новая строка перезаписывает секрет.
    /// </summary>
    [Fact]
    public async Task Update_принимает_новый_секрет()
    {
        var parameters = new FakeParametersService
        {
            CurrentValue = new Parameters()
        };
        parameters.CurrentValue.DatabaseConnection.Password = "couch-secret";
        parameters.CurrentValue.BotSettings.BotToken = "telegram-secret";
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);

        var json = """{"databaseConnection":{"password":"new-couch"},"telegramBotSettings":{"botToken":"new-bot"}}""";
        var ok = await sut.Update(json);

        Assert.True(ok.IsSuccess);
        Assert.Equal("new-couch", parameters.CurrentValue.DatabaseConnection.Password);
        Assert.Equal("new-bot", parameters.CurrentValue.BotSettings.BotToken);
    }

    /// <summary>
    /// Учётка Платформы ЭТрН живёт на организации, в общих настройках её нет.
    /// </summary>
    [Fact]
    public async Task Общие_настройки_ЭТрН_не_хранят_учётку_площадки()
    {
        var parameters = new FakeParametersService { CurrentValue = new Parameters() };
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);

        var saved = await sut.Update("""{"etrnSettings":{"incomingFetchIntervalMinutes":5}}""");
        var current = await sut.Current();

        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error : "");
        Assert.Equal(5, parameters.CurrentValue.EtrnSettings.IncomingFetchIntervalMinutes);
        Assert.False(parameters.CurrentValue.EtrnSettings.Enable);
        Assert.Equal(1, parameters.CurrentValue.EtrnSettings.RequestRetentionDays);
        Assert.Equal(7, parameters.CurrentValue.EtrnSettings.FailedRequestRetentionDays);
        Assert.DoesNotContain("ofdClientId", current);
        Assert.DoesNotContain("ofdClientSecret", current);
    }

    /// <summary>
    /// Флажок и адрес Ветис сохраняются отдельной секцией и попадают в переносимый файл.
    /// Полный адрес сервиса при сохранении сворачивается до площадки: путь 2.1 подставляет код.
    /// </summary>
    [Fact]
    public async Task Update_сохраняет_настройки_Ветис_и_кладёт_их_в_экспорт()
    {
        var parameters = new FakeParametersService { CurrentValue = new Parameters() };
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);
        var json = """{"vetisSettings":{"enable":true,"endpoint":"https://api.vetrf.ru/platform/services/3.0/ApplicationManagementService"}}""";

        var ok = await sut.Update(json);
        var exported = await sut.ExportPortable(CancellationToken.None);

        Assert.True(ok.IsSuccess);
        Assert.True(parameters.CurrentValue.VetisSettings.Enable);
        Assert.Equal(
            "https://api.vetrf.ru",
            parameters.CurrentValue.VetisSettings.Endpoint);
        Assert.True(exported.IsSuccess);
        Assert.Contains("\"enable\": true", exported.Value.Json);
        Assert.Contains("https://api.vetrf.ru", exported.Value.Json);
        Assert.DoesNotContain("ApplicationManagementService", exported.Value.Json);
    }

    /// <summary>
    /// Пустой адрес в форме не хранится: подставляется боевая площадка.
    /// </summary>
    [Fact]
    public async Task Update_пустой_адрес_Ветис_заменяет_боевым()
    {
        var parameters = new FakeParametersService { CurrentValue = new Parameters() };
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);
        var json = """{"vetisSettings":{"enable":true,"endpoint":"  "}}""";

        var ok = await sut.Update(json);

        Assert.True(ok.IsSuccess);
        Assert.Equal(
            "https://api.vetrf.ru",
            parameters.CurrentValue.VetisSettings.Endpoint);
    }

    [Fact]
    public async Task Update_не_пишет_неположительный_пакет_или_период_автогашения()
    {
        var parameters = new FakeParametersService { CurrentValue = new Parameters() };
        parameters.CurrentValue.VetisSettings.Enable = true;
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);
        var json = """{"vetisSettings":{"enable":false,"autoQuenchIntervalMinutes":0,"autoQuenchBatchSize":20}}""";

        var result = await sut.Update(json);

        Assert.True(result.IsFailure);
        Assert.Contains("больше нуля", result.Error);
        Assert.True(parameters.CurrentValue.VetisSettings.Enable);
        Assert.Equal(15, parameters.CurrentValue.VetisSettings.AutoQuenchIntervalMinutes);
    }

    [Fact]
    public async Task Import_не_пишет_неположительный_пакет_автогашения()
    {
        var parameters = new FakeParametersService { CurrentValue = new Parameters() };
        parameters.CurrentValue.VetisSettings.Enable = true;
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);
        var json = """{"formatVersion":1,"vetisSettings":{"enable":false,"autoQuenchIntervalMinutes":15,"autoQuenchBatchSize":0}}""";
        var bytes = Encoding.UTF8.GetBytes(json);
        IFormFile file = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "settings.json");

        var result = await sut.ImportPortable(file, CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Contains("больше нуля", result.Error);
        Assert.True(parameters.CurrentValue.VetisSettings.Enable);
        Assert.Equal(20, parameters.CurrentValue.VetisSettings.AutoQuenchBatchSize);
    }

    /// <summary>
    /// Меню читает gisMtWorkspace в camelCase: пункт виден, когда хотя бы у одной организации включён True API.
    /// </summary>
    [Fact]
    public async Task Current_отдаёт_признак_раздела_ГИС_МТ_в_camelCase()
    {
        var parameters = new FakeParametersService { CurrentValue = new Parameters() };
        var organizations = new FakeOrganizations(enabled: true);
        using var provider = new ServiceCollection()
            .AddScoped<IOrganizationRepository>(_ => organizations)
            .BuildServiceProvider();

        var sut = new ConfigurationApplicationService(
            parameters,
            NullLogger<ConfigurationApplicationService>.Instance,
            provider.GetRequiredService<IServiceScopeFactory>());

        var json = await sut.Current();

        Assert.Contains("\"gisMtWorkspace\"", json);
        Assert.Contains("\"enable\": true", json);
        Assert.DoesNotContain("\"GisMtWorkspace\"", json);
    }

    private sealed class FakeOrganizations(bool enabled) : IOrganizationRepository
    {
        public Task<List<OrganizationEntity>> All() => Task.FromResult(new List<OrganizationEntity>
        {
            new()
            {
                Id = "o1",
                Name = "Орг",
                Inn = "1234567890",
                TrueApiIntegrationSettings = new TrueApiIntegrationSettings { Enable = enabled }
            }
        });

        public Task<Result> Create(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result> Update(OrganizationEntity entity) => throw new NotImplementedException();

        public Task<Result<OrganizationEntity>> GetById(string id) => throw new NotImplementedException();

        public Task<Result<OrganizationEntity>> GetByInn(string inn) => throw new NotImplementedException();

        public Task<Result> Delete(string id) => throw new NotImplementedException();

        public Task<PaginatedResponse<OrganizationEntity>> List(int pageNumber, int pageSize) =>
            throw new NotImplementedException();
    }

    /// <summary>
    /// Пользователь не записывает ни один раздел настроек.
    /// </summary>
    [Fact]
    public async Task Update_пользователь_не_меняет_оповещения()
    {
        var parameters = new FakeParametersService { CurrentValue = new Parameters() };
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);

        var result = await sut.Update("""{"telegramBotSettings":{"chatId":7}}""", UserRole.User);

        Assert.True(result.IsFailure);
        Assert.Equal(RoleAccess.Denied, result.Error);
        Assert.Equal(0, parameters.CurrentValue.BotSettings.ChatId);
    }

    /// <summary>
    /// Менеджер поддержки пишет оповещения и не пишет подключение базы, даже если пароль пришёл маской.
    /// </summary>
    [Fact]
    public async Task Update_менеджер_сохраняет_оповещения_и_не_меняет_базу()
    {
        var parameters = new FakeParametersService { CurrentValue = new Parameters() };
        parameters.CurrentValue.DatabaseConnection.Password = "couch-secret";
        var sut = new ConfigurationApplicationService(parameters, NullLogger<ConfigurationApplicationService>.Instance);

        var denied = await sut.Update(
            """{"databaseConnection":{"enable":true,"password":"***"}}""",
            UserRole.SupportManager);

        Assert.True(denied.IsFailure);
        Assert.Equal(RoleAccess.Denied, denied.Error);
        Assert.False(parameters.CurrentValue.DatabaseConnection.Enable);

        var ok = await sut.Update(
            """{"databaseConnection":{"password":"***"},"telegramBotSettings":{"chatId":7,"botToken":"***"}}""",
            UserRole.SupportManager);

        Assert.True(ok.IsSuccess);
        Assert.Equal(7, parameters.CurrentValue.BotSettings.ChatId);
        Assert.Equal("couch-secret", parameters.CurrentValue.DatabaseConnection.Password);
        Assert.Equal("", parameters.CurrentValue.VetisSettings.Endpoint);
    }

    private sealed class FakeParametersService : IParametersService
    {
        public Parameters CurrentValue { get; set; } = new();

        public Task<Parameters> Current() => Task.FromResult(CurrentValue);

        public Task<bool> Update(Parameters parameters)
        {
            CurrentValue = parameters;
            return Task.FromResult(true);
        }
    }
}
