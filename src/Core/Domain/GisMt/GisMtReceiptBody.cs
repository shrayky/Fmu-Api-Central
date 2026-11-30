using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Domain.Entitys.Organization;

namespace Domain.GisMt;

/// <summary>
/// Тело документа LK_RECEIPT для списания просроченных марок: ИНН, действие EXPIRATION и коды строк акта.
/// Один код уходит в документ один раз: Честный знак отклоняет документ с повторами.
/// </summary>
public static class GisMtReceiptBody
{
    public const string Action = "EXPIRATION";
    public const string DocumentType = "OTHER";
    public const string DocumentName = "Акт списания марок по истечении срока годности";

    private const string DateFormat = "yyyy-MM-dd";
    private const int DocumentIdLength = 8;

    public static string Build(GisMtReceiptEntity receipt, OrganizationEntity organization, DateTime actionDate)
    {
        var date = actionDate.ToString(DateFormat, CultureInfo.InvariantCulture);

        var body = new ReceiptDocument
        {
            Inn = organization.Inn,
            Action = Action,
            ActionDate = date,
            DocumentType = DocumentType,
            DocumentNumber = BuildNumber(receipt, date),
            DocumentDate = date,
            PrimaryDocumentCustomName = DocumentName,
            Products = receipt.Lines
                .Select(line => GisMtCisCodes.Normalize(line.Cis))
                .Where(cis => cis.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(cis => new ReceiptProduct { Cis = cis })
                .ToList()
        };

        return JsonSerializer.Serialize(body);
    }

    private static string BuildNumber(GisMtReceiptEntity receipt, string date)
    {
        var id = (receipt.Id ?? string.Empty).Trim();
        var suffix = id.Length > DocumentIdLength ? id[..DocumentIdLength] : id;

        return suffix.Length == 0 ? date : $"{date}-{suffix}";
    }

    private sealed class ReceiptDocument
    {
        [JsonPropertyName("inn")]
        public string Inn { get; init; } = string.Empty;

        [JsonPropertyName("action")]
        public string Action { get; init; } = string.Empty;

        [JsonPropertyName("action_date")]
        public string ActionDate { get; init; } = string.Empty;

        [JsonPropertyName("document_type")]
        public string DocumentType { get; init; } = string.Empty;

        [JsonPropertyName("document_number")]
        public string DocumentNumber { get; init; } = string.Empty;

        [JsonPropertyName("document_date")]
        public string DocumentDate { get; init; } = string.Empty;

        [JsonPropertyName("primary_document_custom_name")]
        public string PrimaryDocumentCustomName { get; init; } = string.Empty;

        [JsonPropertyName("products")]
        public List<ReceiptProduct> Products { get; init; } = [];
    }

    private sealed class ReceiptProduct
    {
        [JsonPropertyName("cis")]
        public string Cis { get; init; } = string.Empty;
    }
}
