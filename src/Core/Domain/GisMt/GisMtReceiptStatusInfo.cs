using System.Text.Json;
using CSharpFunctionalExtensions;

namespace Domain.GisMt;

/// <summary>
/// Статус обработки акта списания из ответа doc/info: код статуса и ошибки ГИС МТ.
/// Ответ бывает объектом и массивом с одним объектом; ошибки приходят строками и объектами.
/// </summary>
public sealed class GisMtReceiptStatusInfo
{
    public string Status { get; init; } = string.Empty;

    public List<string> Errors { get; init; } = [];

    /// <summary>
    /// Текст ошибок для карточки: причины ГИС МТ через точку с запятой.
    /// </summary>
    public string Text => string.Join("; ", Errors);

    public static Result<GisMtReceiptStatusInfo> Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return Result.Failure<GisMtReceiptStatusInfo>("doc/info вернул пустое тело");

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Array)
            {
                if (root.GetArrayLength() == 0)
                    return Result.Failure<GisMtReceiptStatusInfo>("doc/info вернул пустой массив");

                root = root[0];
            }

            if (root.ValueKind != JsonValueKind.Object)
                return Result.Failure<GisMtReceiptStatusInfo>("doc/info вернул не объект");

            var status = ReadText(root, "status").Trim().ToUpperInvariant();
            if (status.Length == 0)
                return Result.Failure<GisMtReceiptStatusInfo>("doc/info вернул тело без статуса");

            var errors = new List<string>();
            CollectErrors(root, errors);

            return Result.Success(new GisMtReceiptStatusInfo
            {
                Status = status,
                Errors = errors
                    .Where(error => error.Length > 0)
                    .Distinct(StringComparer.Ordinal)
                    .ToList()
            });
        }
        catch (JsonException)
        {
            return Result.Failure<GisMtReceiptStatusInfo>("doc/info вернул не JSON");
        }
    }

    private static void CollectErrors(JsonElement root, List<string> errors)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, "errors", StringComparison.OrdinalIgnoreCase))
            {
                CollectErrorArray(property.Value, errors);
                continue;
            }

            if (string.Equals(property.Name, "errorMessage", StringComparison.OrdinalIgnoreCase)
                || string.Equals(property.Name, "error", StringComparison.OrdinalIgnoreCase))
            {
                var text = ReadText(property.Value, string.Empty);
                if (text.Length > 0)
                    errors.Add(text);
            }
        }
    }

    private static void CollectErrorArray(JsonElement element, List<string> errors)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            errors.Add(element.GetString()?.Trim() ?? string.Empty);
            return;
        }

        if (element.ValueKind == JsonValueKind.Object)
        {
            AddObjectError(element, errors);
            return;
        }

        if (element.ValueKind != JsonValueKind.Array)
            return;

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                errors.Add(item.GetString()?.Trim() ?? string.Empty);
                continue;
            }

            if (item.ValueKind == JsonValueKind.Object)
                AddObjectError(item, errors);
        }
    }

    private static void AddObjectError(JsonElement item, List<string> errors)
    {
        foreach (var name in new[] { "message", "description", "text", "error", "errorMessage", "value" })
        {
            var text = ReadText(item, name);
            if (text.Length == 0)
                continue;

            errors.Add(text);
            break;
        }
    }

    /// <summary>
    /// Строковое поле объекта без учёта регистра имени; число тоже читается, чтобы код ошибки не потерялся.
    /// </summary>
    private static string ReadText(JsonElement element, string name)
    {
        if (name.Length == 0)
            return Scalar(element);

        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                return Scalar(property.Value);
        }

        return string.Empty;
    }

    private static string Scalar(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()?.Trim() ?? string.Empty,
        JsonValueKind.Number => value.ToString(),
        _ => string.Empty
    };
}
