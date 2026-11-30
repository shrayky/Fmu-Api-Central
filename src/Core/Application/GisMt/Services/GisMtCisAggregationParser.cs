using System.Text.Json;
using CSharpFunctionalExtensions;
using Domain.GisMt;

namespace Application.GisMt.Services;

/// <summary>
/// Разбор <c>cises/aggregated/list</c>: объект «код упаковки → вложения первого слоя».
/// Вложения приходят объектом «код → сведения» или массивом кодов. Пустое или битое тело —
/// отказ: без вложений нельзя понять, повторится ли код в акте.
/// </summary>
public static class GisMtCisAggregationParser
{
    public static Result<Dictionary<string, HashSet<string>>> Parse(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return Result.Failure<Dictionary<string, HashSet<string>>>("cises/aggregated/list вернул пустое тело");

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return Result.Failure<Dictionary<string, HashSet<string>>>("cises/aggregated/list вернул не объект");

            var result = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var aggregate in document.RootElement.EnumerateObject())
            {
                var code = GisMtCisCodes.Normalize(aggregate.Name);
                if (code.Length == 0)
                    continue;

                result[code] = ReadChildren(aggregate.Value);
            }

            return Result.Success(result);
        }
        catch (JsonException)
        {
            return Result.Failure<Dictionary<string, HashSet<string>>>("cises/aggregated/list вернул не JSON");
        }
    }

    private static HashSet<string> ReadChildren(JsonElement element)
    {
        var children = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var child in element.EnumerateObject())
                    Add(children, child.Name);
                break;

            case JsonValueKind.Array:
                foreach (var child in element.EnumerateArray())
                    Add(children, Code(child));
                break;
        }

        return children;
    }

    private static string Code(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Object when element.TryGetProperty("cis", out var cis) && cis.ValueKind == JsonValueKind.String
            => cis.GetString() ?? string.Empty,
        _ => string.Empty
    };

    private static void Add(HashSet<string> children, string? value)
    {
        var code = GisMtCisCodes.Normalize(value);
        if (code.Length > 0)
            children.Add(code);
    }
}
