using Application.Configuration.DTO;
using Application.Configuration.Interfaces;
using CSharpFunctionalExtensions;
using Domain.Attributes;
using Domain.Authentication;
using Domain.Configuration;
using Domain.Configuration.Constants;
using Domain.Configuration.Interfaces;
using Domain.Configuration.Options;
using Domain.Entitys.Organization.Interfaces;
using Domain.Vetis;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shared.Json;
using System.Text;
using System.Text.Json;

namespace Application.Configuration.Services;

[AutoRegisterService(ServiceLifetime.Singleton)]
public class ConfigurationApplicationService : IConfigurationApplicationService
{
    private readonly IParametersService _parametersService;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly ILogger<ConfigurationApplicationService> _logger;

    public ConfigurationApplicationService(
        IParametersService parametersService,
        ILogger<ConfigurationApplicationService> logger,
        IServiceScopeFactory? scopeFactory = null)
    {
        _parametersService = parametersService;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    public object AppInformation() => ApplicationInformation.Information();

    public async Task<string> Current()
    {
        var parameters = await _parametersService.Current();
        var forClient = Clone(parameters);
        MaskSecrets(forClient);

        // Словарь, а не анонимный объект: имена ключей уходят в WebApp как есть, без PascalCase от сериализатора.
        var packet = new Dictionary<string, object>
        {
            ["Content"] = forClient,
            ["gisMtWorkspace"] = new GisMtWorkspaceView { Enable = await GisMtWorkspaceEnabled() }
        };

        using var stream = new MemoryStream();
        await JsonSerializer.SerializeAsync(stream, packet, JsonSerializeOptionsProvider.Default());

        stream.Position = 0;
        using var reader = new StreamReader(stream);

        return await reader.ReadToEndAsync();
    }

    /// <summary>
    /// Пункт меню «ГИС МТ» виден, если хотя бы у одной организации включён True API.
    /// </summary>
    private async Task<bool> GisMtWorkspaceEnabled()
    {
        if (_scopeFactory is null)
            return false;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var organizations = scope.ServiceProvider.GetRequiredService<IOrganizationRepository>();
            var all = await organizations.All();

            return all.Any(organization => organization.TrueApiIntegrationSettings?.Enable == true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось определить доступность раздела ГИС МТ");
            return false;
        }
    }

    public async Task<Result> Update(string jsonConfiguration, string? role = null)
    {
        try
        {
            using var stream = new MemoryStream();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(jsonConfiguration);
            await writer.FlushAsync();

            stream.Position = 0;

            var parameters = await JsonSerializer.DeserializeAsync<Parameters>(stream, JsonSerializeOptionsProvider.Default());
            if (parameters == null)
            {
                _logger.LogError("Не удалось десериализовать конфигурацию из входящего json");
                return Result.Failure("Не удалось прочитать настройки");
            }

            var current = await _parametersService.Current();
            parameters.Security ??= new();
            current.Security ??= new();
            parameters.Security.PasswordConfigured = current.Security.PasswordConfigured;
            parameters.VetisSettings ??= new();
            var numbers = parameters.VetisSettings.CheckAutoQuenchNumbers();
            if (numbers.IsFailure)
                return numbers;

            parameters.EtrnSettings ??= new();
            var etrn = parameters.EtrnSettings.Check();
            if (etrn.IsFailure)
                return etrn;

            RestoreMaskedSecrets(parameters, current);

            // Маски секретов уже восстановлены: иначе пароль базы выглядит изменённым.
            // Площадка Ветис нормализуется ниже и в это сравнение не входит.
            if (RoleAccess.DeniedSections(role, current, parameters).Count > 0)
                return Result.Failure(RoleAccess.Denied);

            parameters.VetisSettings.Endpoint = VetisEndpoints.Origin(parameters.VetisSettings.Endpoint);
            RoleAccess.RestoreForbidden(role, current, parameters);

            return await _parametersService.Update(parameters)
                ? Result.Success()
                : Result.Failure("Не удалось сохранить настройки");

        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Ошибка разбора входящего JSON конфигурации");
            return Result.Failure("Ошибка разбора настроек");
        }
    }

    public async Task<Result<PortableSettingsFile>> ExportPortable(CancellationToken cancellationToken)
    {
        try
        {
            var current = await _parametersService.Current();
            var portable = new PortableSettings
            {
                ExportedAt = DateTime.Now,
                LoggerSettings = current.LoggerSettings,
                TelegramBotSettings = current.BotSettings,
                SoftwareUpdateSettings = current.SoftwareUpdateSettings,
                VetisSettings = current.VetisSettings
            };

            var json = await JsonHelpers.SerializeAsync(portable);
            return Result.Success(new PortableSettingsFile
            {
                FileName = $"fmu-api-central-settings-{DateTime.Now:yyyyMMdd-HHmmss}.json",
                Json = json
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка экспорта настроек приложения");
            return Result.Failure<PortableSettingsFile>($"Ошибка экспорта настроек: {ex.Message}");
        }
    }

    public async Task<Result> ImportPortable(IFormFile file, CancellationToken cancellationToken)
    {
        try
        {
            if (file.Length == 0)
                return Result.Failure("Файл настроек пуст");

            using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8);
            var json = await reader.ReadToEndAsync(cancellationToken);
            var portable = JsonSerializer.Deserialize<PortableSettings>(json, JsonSerializeOptionsProvider.Default());
            if (portable == null)
                return Result.Failure("Не удалось прочитать файл настроек");

            if (portable.FormatVersion != 0 && portable.FormatVersion != PortableSettings.CurrentFormatVersion)
                return Result.Failure($"Неподдерживаемая версия формата настроек: {portable.FormatVersion}");

            var current = await _parametersService.Current();
            if (portable.LoggerSettings != null)
                current.LoggerSettings = portable.LoggerSettings;
            if (portable.TelegramBotSettings != null)
                current.BotSettings = portable.TelegramBotSettings;
            if (portable.SoftwareUpdateSettings != null)
                current.SoftwareUpdateSettings = portable.SoftwareUpdateSettings;
            if (portable.VetisSettings != null)
            {
                var numbers = portable.VetisSettings.CheckAutoQuenchNumbers();
                if (numbers.IsFailure)
                    return numbers;

                current.VetisSettings = portable.VetisSettings;
            }

            var updated = await _parametersService.Update(current);
            if (!updated)
                return Result.Failure("Не удалось сохранить импортированные настройки");

            _logger.LogInformation("Импортированы переносимые настройки приложения");
            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка импорта настроек приложения");
            return Result.Failure($"Ошибка импорта настроек: {ex.Message}");
        }
    }

    private static Parameters Clone(Parameters source)
    {
        var json = JsonSerializer.Serialize(source, JsonSerializeOptionsProvider.Default());
        return JsonSerializer.Deserialize<Parameters>(json, JsonSerializeOptionsProvider.Default())
               ?? new Parameters();
    }

    private static void MaskSecrets(Parameters parameters)
    {
        parameters.DatabaseConnection.Password = SecretMask.ForClient(parameters.DatabaseConnection.Password);
        parameters.BotSettings.BotToken = SecretMask.ForClient(parameters.BotSettings.BotToken);
    }

    private static void RestoreMaskedSecrets(Parameters incoming, Parameters current)
    {
        incoming.DatabaseConnection.Password = SecretMask.Restore(
            incoming.DatabaseConnection.Password,
            current.DatabaseConnection.Password);
        incoming.BotSettings.BotToken = SecretMask.Restore(
            incoming.BotSettings.BotToken,
            current.BotSettings.BotToken);
    }
}
