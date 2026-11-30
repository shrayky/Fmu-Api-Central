using System.Text.Json.Serialization;
using Domain.Entitys.Interfaces;

namespace Domain.GisMt;

/// <summary>
/// Запись журнала вызовов True API: успешная живёт сутки, запись с ошибкой — семь суток.
/// </summary>
public sealed class GisMtRequestEntity : IHaveStringId
{
    public const int MaxErrorLength = 300;

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("method")]
    public string Method { get; set; } = string.Empty;

    [JsonPropertyName("parameters")]
    public string Parameters { get; set; } = string.Empty;

    [JsonPropertyName("organizationId")]
    public string OrganizationId { get; set; } = string.Empty;

    [JsonPropertyName("completed")]
    public bool Completed { get; set; }

    [JsonPropertyName("error")]
    public string Error { get; set; } = string.Empty;

    [JsonPropertyName("requestBody")]
    public string RequestBody { get; set; } = string.Empty;

    [JsonPropertyName("responseBody")]
    public string ResponseBody { get; set; } = string.Empty;

    [JsonPropertyName("hasResponse")]
    public bool HasResponse { get; set; }

    [JsonPropertyName("createdAt")]
    public long CreatedAt { get; set; }

    public static GisMtRequestEntity From(
        string method,
        string parameters,
        string organizationId,
        bool completed,
        string error,
        string requestBody,
        string responseBody,
        DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Method = method,
        Parameters = parameters,
        OrganizationId = organizationId,
        Completed = completed,
        Error = Truncate(error),
        RequestBody = requestBody,
        ResponseBody = responseBody,
        HasResponse = !string.IsNullOrWhiteSpace(responseBody),
        CreatedAt = now.ToUnixTimeSeconds()
    };

    private static string Truncate(string? error)
    {
        var text = error ?? "";
        return text.Length > MaxErrorLength ? text[..MaxErrorLength] : text;
    }
}

/// <summary>
/// Ошибка HTTP приходит от клиента строкой «url вернул 500: {json}». В журнал идёт короткий текст
/// (путь и код ответа), а тело ответа Честного знака — отдельным полем: иначе обрезка ошибки
/// до 300 символов оставит от тела огрызок, а от длинного адреса не останется и кода.
/// </summary>
public static class GisMtHttpError
{
    private const string Marker = " вернул ";

    public static string Text(string error)
    {
        var at = error.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0)
            return error;

        var tail = error[at..];
        var colon = tail.IndexOf(':');
        if (colon >= 0)
            tail = tail[..colon];

        return $"{Path(error[..at].Trim())} {tail.Trim()}".Trim();
    }

    public static string Body(string error)
    {
        var at = error.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0)
            return string.Empty;

        var colon = error.IndexOf(':', at + Marker.Length);
        if (colon < 0 || colon + 1 >= error.Length)
            return string.Empty;

        return error[(colon + 1)..].Trim();
    }

    /// <summary>
    /// От адреса остаётся путь без схемы, хоста и параметров: они длиннее самой ошибки.
    /// </summary>
    private static string Path(string address)
    {
        var query = address.IndexOf('?');
        if (query >= 0)
            address = address[..query];

        var scheme = address.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0)
        {
            var slash = address.IndexOf('/', scheme + 3);
            address = slash < 0 ? "/" : address[slash..];
        }

        return address.Length == 0 ? "/" : address;
    }
}

/// <summary>
/// Сроки хранения журнала: ровно срок запись остаётся, на секунду старше удаляется.
/// </summary>
public static class GisMtRequestRetention{
    public static readonly TimeSpan Success = TimeSpan.FromDays(1);

    public static readonly TimeSpan Failure = TimeSpan.FromDays(7);

    public static bool Expired(GisMtRequestEntity request, DateTimeOffset now) =>
        Expired(request, now, Success, Failure);

    public static bool Expired(
        GisMtRequestEntity request,
        DateTimeOffset now,
        TimeSpan success,
        TimeSpan failure) =>
        Expired(request.Completed, request.CreatedAt, now, success, failure);

    public static bool Expired(bool completed, long createdAt, DateTimeOffset now) =>
        Expired(completed, createdAt, now, Success, Failure);

    public static bool Expired(
        bool completed,
        long createdAt,
        DateTimeOffset now,
        TimeSpan success,
        TimeSpan failure) =>
        now - DateTimeOffset.FromUnixTimeSeconds(createdAt) > (completed ? success : failure);

    public static TimeSpan Retention(bool completed) => completed ? Success : Failure;
}

/// <summary>
/// Отбор журнала запросов для экрана «Запросы».
/// </summary>
public sealed class GisMtRequestQuery
{
    public string OrganizationId { get; set; } = string.Empty;

    public string Method { get; set; } = string.Empty;

    public bool? Completed { get; set; }

    public DateTimeOffset? From { get; set; }

    public DateTimeOffset? To { get; set; }

    public int Skip { get; set; }

    public int Limit { get; set; } = 50;
}
