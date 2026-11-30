using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CSharpFunctionalExtensions;
using Domain.Configuration.Interfaces;
using Domain.GisMt.Entity;
using Domain.GisMt.Interfaces;
using Microsoft.Extensions.Logging;

namespace CouchDb.Repositories;

/// <summary>
/// Читает fmu-api-central-gismt-marks постранично и ничего в неё не пишет.
/// Пустой успех — только HTTP 404 и пустой _all_docs. Выключенная база и строки без data
/// закрыли бы перенос ключом gismt-marks, хотя марки в SQLite не попали.
/// </summary>
public sealed class GisMtLegacyMarkSource : IGisMtLegacyMarkSource
{
    public const string DatabaseName = "fmu-api-central-gismt-marks";

    private const int PageSize = 100;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IParametersService _parameters;
    private readonly ILogger<GisMtLegacyMarkSource> _logger;

    public GisMtLegacyMarkSource(
        IHttpClientFactory httpClientFactory,
        IParametersService parameters,
        ILogger<GisMtLegacyMarkSource> logger)
    {
        _httpClientFactory = httpClientFactory;
        _parameters = parameters;
        _logger = logger;
    }

    public async Task<Result<List<GisMtMarkEntity>>> Read(CancellationToken cancellationToken)
    {
        try
        {
            var connection = (await _parameters.Current()).DatabaseConnection;
            if (!connection.Enable)
                return Result.Failure<List<GisMtMarkEntity>>("CouchDB выключена: перенос старых марок не выполнен");

            using var http = _httpClientFactory.CreateClient("CouchDbState");
            http.BaseAddress = new Uri(connection.NetAddress);
            var token = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{connection.UserName}:{connection.Password}"));
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);

            var probe = await http.GetAsync("/" + DatabaseName, cancellationToken);
            if (probe.StatusCode == System.Net.HttpStatusCode.NotFound)
                return Result.Success(new List<GisMtMarkEntity>());

            if (!probe.IsSuccessStatusCode)
                return Result.Failure<List<GisMtMarkEntity>>("Не удалось прочитать старые марки ГИС МТ");

            return await Pages(http, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не удалось прочитать старые марки ГИС МТ");
            return Result.Failure<List<GisMtMarkEntity>>("Не удалось прочитать старые марки ГИС МТ");
        }
    }

    private async Task<Result<List<GisMtMarkEntity>>> Pages(HttpClient http, CancellationToken cancellationToken)
    {
        var marks = new List<GisMtMarkEntity>();
        string? start = null;

        while (true)
        {
            var url = $"/{DatabaseName}/_all_docs?include_docs=true&limit={PageSize}";
            if (start is not null)
                url += "&skip=1&startkey=" + Uri.EscapeDataString(JsonSerializer.Serialize(start));

            var response = await http.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return Result.Failure<List<GisMtMarkEntity>>("Не удалось прочитать старые марки ГИС МТ");

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var page = ReadPage(body);
            if (page.Broken)
                return Result.Failure<List<GisMtMarkEntity>>("Старые марки ГИС МТ пришли без объекта data");

            marks.AddRange(page.Marks);

            if (page.RowCount < PageSize || string.IsNullOrEmpty(page.LastId) || page.LastId == start)
                break;

            start = page.LastId;
        }

        return Result.Success(marks);
    }

    private static Page ReadPage(string body)
    {
        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
            return new Page([], 0, null, true);

        var marks = new List<GisMtMarkEntity>();
        string? lastId = null;
        var count = 0;

        foreach (var row in rows.EnumerateArray())
        {
            count++;
            lastId = row.TryGetProperty("id", out var idElement) ? idElement.GetString() : null;
            if (string.IsNullOrEmpty(lastId) || lastId[0] == '_')
                continue;

            if (!row.TryGetProperty("doc", out var doc)
                || doc.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                || !doc.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Object)
                return new Page([], count, lastId, true);

            var mark = data.Deserialize<GisMtMarkEntity>(JsonSerializerOptions.Web);
            if (mark is null)
                continue;

            if (string.IsNullOrEmpty(mark.Id))
                mark.Id = lastId;

            marks.Add(mark);
        }

        return new Page(marks, count, lastId, false);
    }

    private sealed record Page(List<GisMtMarkEntity> Marks, int RowCount, string? LastId, bool Broken);
}
