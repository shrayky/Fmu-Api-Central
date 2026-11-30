using System.Text.Json;
using CSharpFunctionalExtensions;

namespace Application.GisMt.Services;

/// <summary>
/// Разбор ответов True API для остатков: страница <c>cises/search</c> и пачка <c>cises/info</c>.
/// Пустое или битое тело — отказ: иначе проход закрывает сутки, не увидев остатков.
/// </summary>
public static class GisMtCisInfoParser
{
    /// <summary>
    /// Строка страницы поиска: код, sGTIN и дата эмиссии для курсора следующей страницы.
    /// </summary>
    public sealed record SearchItem(string Cis, string Sgtin, string EmissionDate);

    public sealed record SearchPage(bool IsLastPage, List<SearchItem> Items);

    public static Result<SearchPage> ParseSearch(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return Result.Failure<SearchPage>("cises/search вернул пустое тело");

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return Result.Failure<SearchPage>("cises/search вернул не объект");

            if (!root.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array)
                return Result.Failure<SearchPage>("cises/search вернул объект без массива result");

            var isLastPage = root.TryGetProperty("isLastPage", out var flag)
                && flag.ValueKind == JsonValueKind.True;

            var items = new List<SearchItem>();

            foreach (var item in results.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                var emission = item.TryGetProperty("emissionDate", out var date) && date.ValueKind == JsonValueKind.String
                    ? date.GetString() ?? string.Empty
                    : string.Empty;

                items.Add(new SearchItem(
                    Text(item, "cis"),
                    Text(item, "sgtin"),
                    emission));
            }

            return Result.Success(new SearchPage(isLastPage, items));
        }
        catch (JsonException)
        {
            return Result.Failure<SearchPage>("cises/search вернул не JSON");
        }
    }

    /// <summary>
    /// Пачка cises/info: сведения о кодах без отклонённых Честным знаком.
    /// </summary>
    public static Result<List<Domain.GisMt.GisMtCisInfo>> ParseCisInfo(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return Result.Failure<List<Domain.GisMt.GisMtCisInfo>>("cises/info вернул пустое тело");

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return Result.Failure<List<Domain.GisMt.GisMtCisInfo>>("cises/info вернул не массив");

            if (document.RootElement.GetArrayLength() == 0)
                return Result.Failure<List<Domain.GisMt.GisMtCisInfo>>("cises/info вернул пустой список");

            var result = new List<Domain.GisMt.GisMtCisInfo>();

            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                if (item.TryGetProperty("errorCode", out var error)
                    && error.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(error.GetString()))
                    continue;

                if (!item.TryGetProperty("cisInfo", out var cisInfo) || cisInfo.ValueKind != JsonValueKind.Object)
                    continue;

                result.Add(ToCisInfo(cisInfo));
            }

            // Пачка из одних errorCode не должна выглядеть пустым успехом: иначе сутки закроются,
            // а эти коды до следующего дня не повторятся.
            if (result.Count == 0)
                return Result.Failure<List<Domain.GisMt.GisMtCisInfo>>("cises/info не вернул сведений ни по одному коду");

            return Result.Success(result);
        }
        catch (JsonException)
        {
            return Result.Failure<List<Domain.GisMt.GisMtCisInfo>>("cises/info вернул не JSON");
        }
    }

    private static Domain.GisMt.GisMtCisInfo ToCisInfo(JsonElement element) => new()
    {
        Cis = Text(element, "cis"),
        RequestedCis = Text(element, "requestedCis"),
        Sgtin = Text(element, "printView"),
        Gtin = Text(element, "gtin"),
        OwnerInn = Text(element, "ownerInn"),
        OwnerName = Text(element, "ownerName"),
        ProducerInn = Text(element, "producerInn"),
        Status = Text(element, "status"),
        PackageType = Text(element, "packageType"),
        ProductGroup = Text(element, "productGroup"),
        ProductGroupId = Int(element, "productGroupId"),
        ExpireDate = Moment(element, "expireDate") ?? Moment(element, "expirationDate"),
        MarkWithdraw = Flag(element, "markWithdraw")
    };

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() ?? string.Empty
            : string.Empty;

    private static int Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var number)
            ? number
            : 0;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
        && (value.ValueKind == JsonValueKind.True
            || (value.ValueKind == JsonValueKind.String
                && bool.TryParse(value.GetString(), out var flag)
                && flag));

    private static DateTime? Moment(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            return null;

        return DateTime.TryParse(value.GetString(), out var parsed)
            ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc)
            : null;
    }
}
