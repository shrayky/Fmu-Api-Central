using Domain.Attributes;
using Domain.Configuration.Options;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Reflection;
using TrueApiIntegration.Services;
using TrueApiIntegration.Workers;

namespace TrueApiIntegration;

public static class TrueApiIntegrationRegistration
{
    public static IServiceCollection AddTrueApiIntegration(this IServiceCollection services)
    {
        services.AddAutoRegisteredServices([Assembly.GetExecutingAssembly()]);

        services.AddHttpClient("TrueApiIntegration", client =>
        {
            // Запасной таймаут токена: рабочее значение TrueApiAuthService берёт из настроек.
            client.Timeout = TimeSpan.FromSeconds(ServerSettings.DefaultGisMtTokenTimeoutSeconds);
            client.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));
        });

        services.AddHttpClient(GisMtTrueApiClient.HttpClientName, client =>
        {
            // Запасной таймаут: рабочее значение GisMtTrueApiClient.Send берёт из настроек.
            client.Timeout = GisMtTrueApiClient.DefaultTimeout;
            client.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));
        });

        services.AddHostedService<TrueApiTokenLoaderWorker>();
        services.AddHostedService<CrptViolationsLoaderWorker>();
        services.AddHostedService<GisMtDirectWorker>();

        return services;
    }
}
