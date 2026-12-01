using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;
using Domain.Attributes;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TrueApiIntegration.Services;

/// <summary>
/// Запросы МОД к сайту Честного знака. Тот же хост и Bearer, что у статистики отклонений: True API МОД не создаёт.
/// </summary>
[AutoRegisterService(ServiceLifetime.Singleton)]
public class CrptManufactureClient(
    IHttpClientFactory httpClientFactory,
    ILogger<CrptManufactureClient> logger) : ICrptManufactureClient
{
    private const string Url = "https://markirovka.crpt.ru";
    private const string SearchPath = "/bff-elk/v1/manufacture/search";
    private const string AddressPath = "/bff-elk/v1/address-data/address/fias";
    private const string AddPath = "/bff-elk/v1/manufacture/add";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly ILogger<CrptManufactureClient> _logger = logger;

    public Task<Result<string>> Search(string token, int productGroupId, int page, CancellationToken cancellationToken = default)
    {
        var path = $"{SearchPath}?productGroupId={productGroupId}&statusExt=true";
        if (page > 0)
            path += $"&page={page}";

        return Send(HttpMethod.Get, path, token, null, cancellationToken);
    }

    public Task<Result<string>> Address(string token, string fiasId, CancellationToken cancellationToken = default) =>
        Send(
            HttpMethod.Get,
            $"{AddressPath}?fiasId={Uri.EscapeDataString(fiasId)}",
            token,
            null,
            cancellationToken);

    public Task<Result<string>> Add(string token, int productGroupId, string fiasId, CancellationToken cancellationToken = default) =>
        Send(
            HttpMethod.Post,
            AddPath,
            token,
            JsonContent.Create(new AddPayload(productGroupId, fiasId)),
            cancellationToken);

    private async Task<Result<string>> Send(
        HttpMethod method,
        string path,
        string token,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        try
        {
            using var httpClient = _httpClientFactory.CreateClient("TrueApiIntegration");
            httpClient.BaseAddress = new Uri(Url);
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var request = new HttpRequestMessage(method, path);
            request.Content = content;

            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
                return Result.Failure<string>($"{Url}{path} вернул {(int)response.StatusCode}: {body}");

            return Result.Success(body);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка запроса МОД {Method} {Path}", method, path);
            return Result.Failure<string>(ex.Message);
        }
    }

    private sealed record AddPayload(
        [property: JsonPropertyName("productGroupId")] int ProductGroupId,
        [property: JsonPropertyName("fiasId")] string FiasId);
}
