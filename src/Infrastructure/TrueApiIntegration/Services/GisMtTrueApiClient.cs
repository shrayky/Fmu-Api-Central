using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CSharpFunctionalExtensions;
using Domain.Attributes;
using Domain.Configuration.Interfaces;
using Domain.GisMt;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TrueApiIntegration.Services;

/// <summary>
/// Клиент True API Честного знака для прямой работы Central с ГИС МТ.
/// Пути и тела запросов повторяют приложение fmu-api.
/// </summary>
[AutoRegisterService(ServiceLifetime.Scoped)]
public class GisMtTrueApiClient(
    IHttpClientFactory httpClientFactory,
    IParametersService parameters,
    ILogger<GisMtTrueApiClient> logger) : IGisMtTrueApiClient
{
    public const string HttpClientName = "GisMtTrueApi";
    public const string BaseUrl = "https://markirovka.crpt.ru";

    /// <summary>
    /// Запасной таймаут клиента до чтения настроек. Рабочее значение — ServerSettings.TrueApiTimeout().
    /// </summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(3);

    private const string TimeoutError = "True API не ответил за отведённое время";

    private const string ParticipantsPath = "/api/v3/true-api/participants";
    private const string DocListPath = "/api/v4/true-api/doc/list";
    private const string DocInfoPath = "/api/v4/true-api/doc/{0}/info";
    private const string CisesInfoPath = "/api/v3/true-api/cises/info";
    private const string AggregatedListPath = "/api/v3/true-api/cises/aggregated/list";
    private const string CisesSearchPath = "/api/v4/true-api/cises/search";
    private const string ProductInfoPath = "/api/v4/true-api/product/info";
    private const string CreateDocumentPath = "/api/v3/true-api/lk/documents/create";

    private const int CisesBatch = 1000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IParametersService _parameters = parameters;
    private readonly ILogger<GisMtTrueApiClient> _logger = logger;

    public async Task<Result<GisMtParticipants>> Participants(
        string token,
        string inn,
        CancellationToken cancellationToken = default)
    {
        var url = $"{BaseUrl}{ParticipantsPath}?inns={Uri.EscapeDataString(inn)}";
        var body = await Send(HttpMethod.Get, url, token, null, cancellationToken);
        if (body.IsFailure)
            return Result.Failure<GisMtParticipants>(body.Error);

        List<string> groups;

        try
        {
            groups = ParseProductGroups(body.Value);
        }
        catch (JsonException)
        {
            // Разбор падает до записи журнала, поэтому тело ответа уходит в строку ошибки:
            // сервис разделит её на короткий текст и тело для журнала.
            return Result.Failure<GisMtParticipants>($"{ParticipantsPath} вернул 200 без JSON: {body.Value}");
        }

        return Result.Success(new GisMtParticipants
        {
            Json = body.Value,
            Groups = groups
        });
    }

    public Task<Result<string>> DocumentList(
        string token,
        string productGroup,
        string receiverInn,
        DateTime dateFrom,
        DateTime dateTo,
        IReadOnlyCollection<string> documentTypes,
        string? did = null,
        string? orderedColumnValue = null,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>
        {
            $"pg={Uri.EscapeDataString(productGroup)}",
            $"dateFrom={Uri.EscapeDataString(ToCrptDate(dateFrom))}",
            $"dateTo={Uri.EscapeDataString(ToCrptDate(dateTo))}",
            "limit=100",
            "order=ASC"
        };

        query.AddRange(documentTypes.Select(type => $"documentType={Uri.EscapeDataString(type)}"));

        if (!string.IsNullOrWhiteSpace(did) && !string.IsNullOrWhiteSpace(orderedColumnValue))
        {
            query.Add($"did={Uri.EscapeDataString(did)}");
            query.Add($"orderedColumnValue={Uri.EscapeDataString(orderedColumnValue)}");
            query.Add("pageDir=NEXT");
        }

        _logger.LogInformation(
            "Запрос списка документов ГИС МТ: inn={Inn}, pg={Pg}, from={From}, to={To}",
            receiverInn, productGroup, dateFrom, dateTo);

        return Send(
            HttpMethod.Get,
            $"{BaseUrl}{DocListPath}?{string.Join("&", query)}",
            token,
            null,
            cancellationToken);
    }

    public Task<Result<string>> DocumentInfo(
        string token,
        string documentId,
        string productGroup,
        CancellationToken cancellationToken = default)
    {
        var path = string.Format(CultureInfo.InvariantCulture, DocInfoPath, Uri.EscapeDataString(documentId));
        var url = $"{BaseUrl}{path}?body=true&content=true&pg={Uri.EscapeDataString(productGroup)}";

        return Send(HttpMethod.Get, url, token, null, cancellationToken);
    }

    public async Task<Result<List<string>>> CisesInfo(
        string token,
        IReadOnlyCollection<string> cises,
        string? productGroup = null,
        CancellationToken cancellationToken = default)
    {
        var bodies = new List<string>();
        var path = string.IsNullOrWhiteSpace(productGroup)
            ? CisesInfoPath
            : $"{CisesInfoPath}?pg={Uri.EscapeDataString(productGroup)}";

        foreach (var batch in cises.Chunk(CisesBatch))
        {
            var content = new StringContent(
                JsonSerializer.Serialize(batch, JsonOptions),
                Encoding.UTF8,
                "application/json");

            var body = await Send(HttpMethod.Post, $"{BaseUrl}{path}", token, content, cancellationToken);
            if (body.IsFailure)
                return Result.Failure<List<string>>(body.Error);

            bodies.Add(body.Value);
        }

        return Result.Success(bodies);
    }

    public async Task<Result<List<string>>> AggregatedList(
        string token,
        IReadOnlyCollection<string> cises,
        string? productGroup = null,
        CancellationToken cancellationToken = default)
    {
        var bodies = new List<string>();
        var path = string.IsNullOrWhiteSpace(productGroup)
            ? AggregatedListPath
            : $"{AggregatedListPath}?pg={Uri.EscapeDataString(productGroup)}";

        foreach (var batch in cises.Chunk(CisesBatch))
        {
            var content = new StringContent(
                JsonSerializer.Serialize(batch, JsonOptions),
                Encoding.UTF8,
                "application/json");

            var body = await Send(HttpMethod.Post, $"{BaseUrl}{path}", token, content, cancellationToken);
            if (body.IsFailure)
                return Result.Failure<List<string>>(body.Error);

            bodies.Add(body.Value);
        }

        return Result.Success(bodies);
    }

    public Task<Result<string>> CisesSearch(
        string token,
        string productGroup,
        string status,
        int perPage = 1000,
        string? lastEmissionDate = null,
        string? sgtin = null,
        CancellationToken cancellationToken = default)
    {
        var request = new CisSearchRequest
        {
            Filter = new CisSearchFilter
            {
                ProductGroups = [productGroup],
                States = [new CisSearchState { Status = status }]
            },
            Pagination = new CisSearchPagination
            {
                PerPage = perPage > 0 ? perPage : CisesBatch,
                LastEmissionDate = lastEmissionDate,
                Sgtin = sgtin
            }
        };

        var content = new StringContent(
            JsonSerializer.Serialize(request, JsonOptions),
            Encoding.UTF8,
            "application/json");

        return Send(HttpMethod.Post, $"{BaseUrl}{CisesSearchPath}", token, content, cancellationToken);
    }

    public Task<Result<string>> ProductInfo(
        string token,
        IReadOnlyCollection<string> gtins,
        CancellationToken cancellationToken = default)
    {
        var content = JsonContent.Create(new { gtins });

        return Send(HttpMethod.Post, $"{BaseUrl}{ProductInfoPath}", token, content, cancellationToken);
    }

    public async Task<Result<string>> CreateReceipt(
        string token,
        string productGroup,
        string productDocument,
        string signature,
        CancellationToken cancellationToken = default)
    {
        var url = $"{BaseUrl}{CreateDocumentPath}?pg={Uri.EscapeDataString(productGroup)}";
        var request = new CreateDocumentRequest
        {
            ProductDocument = Convert.ToBase64String(Encoding.UTF8.GetBytes(productDocument)),
            Signature = signature
        };

        var content = new StringContent(
            JsonSerializer.Serialize(request, JsonOptions),
            Encoding.UTF8,
            "application/json");

        var body = await Send(HttpMethod.Post, url, token, content, cancellationToken);
        if (body.IsFailure)
            return body;

        var documentId = ParseDocumentId(body.Value);
        if (documentId.Length > 0)
            return Result.Success(documentId);

        // Тело уходит в ошибку после двоеточия: GisMtHttpError разделит её на короткий текст
        // и тело для журнала, как у отказов HTTP.
        var reason = $"{CreateDocumentPath} вернул 200 без идентификатора документа";
        return Result.Failure<string>(
            string.IsNullOrWhiteSpace(body.Value) ? reason : $"{reason}: {body.Value}");
    }

    private async Task<Result<string>> Send(
        HttpMethod method,
        string url,
        string token,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        var timeout = (await _parameters.Current()).ServerSettings.TrueApiTimeout();

        try
        {
            using var client = _httpClientFactory.CreateClient(HttpClientName);
            // Клиент создаётся на запрос, поэтому таймаут берётся из текущих настроек без перезапуска.
            client.Timeout = timeout;
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Content = content;

            using var response = await client.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
                return Result.Failure<string>($"{url} вернул {(int)response.StatusCode}: {body}");

            return Result.Success(body);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            // Истёк Timeout клиента, а не токен вызова: это ответ «не успел», а не остановка процесса.
            _logger.LogError(
                "True API не ответил за {Seconds} с: {Method} {Url}",
                timeout.TotalSeconds,
                method,
                url);
            return Result.Failure<string>(TimeoutError);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ошибка запроса True API {Method} {Url}", method, url);
            return Result.Failure<string>(ex.Message);
        }
    }

    private static string ToCrptDate(DateTime value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static List<string> ParseProductGroups(string body)
    {
        var groups = new List<string>();

        if (string.IsNullOrWhiteSpace(body))
            return groups;

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var participant in root.EnumerateArray())
                CollectGroups(participant, groups);
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            CollectGroups(root, groups);
        }

        return groups
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void CollectGroups(JsonElement participant, List<string> groups)
    {
        if (participant.ValueKind != JsonValueKind.Object)
            return;

        foreach (var property in participant.EnumerateObject())
        {
            if (!IsProductGroups(property.Name) || property.Value.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var item in property.Value.EnumerateArray())
            {
                var name = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                if (!string.IsNullOrWhiteSpace(name))
                    groups.Add(name.Trim());
            }
        }
    }

    private static bool IsProductGroups(string name) =>
        string.Equals(name, "productGroups", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "product_groups", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// lk/documents/create отдаёт идентификатор документа обычным текстом, без JSON-обёртки:
    /// JsonDocument.Parse на таком теле падает. Встречается и JSON-строка в кавычках, и объект с полем id —
    /// понимаем все три вида, а всё остальное считаем ответом без идентификатора.
    /// </summary>
    private static string ParseDocumentId(string body)
    {
        var text = body?.Trim() ?? string.Empty;

        if (text.Length == 0)
            return string.Empty;

        if (text[0] != '{' && text[0] != '[' && text[0] != '"')
            return DocumentId(text);

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;

            if (root.ValueKind == JsonValueKind.String)
                return DocumentId(root.GetString());

            if (root.ValueKind != JsonValueKind.Object)
                return string.Empty;

            foreach (var property in root.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String
                    && string.Equals(property.Name, "id", StringComparison.OrdinalIgnoreCase))
                    return DocumentId(property.Value.GetString());
            }
        }
        catch (JsonException)
        {
            // Разбор падает до записи журнала: тело остаётся в ошибке, а отправка становится отказом, не 500.
        }

        return string.Empty;
    }

    /// <summary>
    /// Идентификатор документа True API — UUID. Прочий текст ответа идентификатором не считается:
    /// HTML-страница прокси или «ok» не должны стать номером документа на акте.
    /// </summary>
    private static string DocumentId(string? value)
    {
        var text = value?.Trim() ?? string.Empty;
        return Guid.TryParse(text, out _) ? text : string.Empty;
    }

    private sealed class CreateDocumentRequest
    {
        [JsonPropertyName("document_format")]
        public string DocumentFormat { get; init; } = "MANUAL";

        [JsonPropertyName("type")]
        public string Type { get; init; } = GisMtReceiptRules.ReceiptKind;

        [JsonPropertyName("product_document")]
        public string ProductDocument { get; init; } = string.Empty;

        [JsonPropertyName("signature")]
        public string Signature { get; init; } = string.Empty;
    }

    private sealed class CisSearchRequest
    {
        [JsonPropertyName("filter")]
        public CisSearchFilter Filter { get; init; } = new();

        [JsonPropertyName("pagination")]
        public CisSearchPagination? Pagination { get; init; }
    }

    private sealed class CisSearchFilter
    {
        [JsonPropertyName("states")]
        public List<CisSearchState> States { get; init; } = [];

        [JsonPropertyName("productGroups")]
        public List<string> ProductGroups { get; init; } = [];
    }

    private sealed class CisSearchState
    {
        [JsonPropertyName("status")]
        public string Status { get; init; } = string.Empty;
    }

    private sealed class CisSearchPagination
    {
        [JsonPropertyName("perPage")]
        public int PerPage { get; init; } = CisesBatch;

        [JsonPropertyName("lastEmissionDate")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? LastEmissionDate { get; init; }

        [JsonPropertyName("sgtin")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Sgtin { get; init; }

        [JsonPropertyName("direction")]
        public int Direction { get; init; }
    }
}
