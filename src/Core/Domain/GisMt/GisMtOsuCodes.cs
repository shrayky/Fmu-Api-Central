using System.Text.RegularExpressions;

namespace Domain.GisMt;

/// <summary>
/// Регулярное выражение НомУпак объёмно-сортового учёта: GTIN и количество, не код маркировки.
/// Честный знак в cises/info такой строки не знает и отвечает 404.
/// </summary>
public static class GisMtOsuCodes
{
    /// <summary>
    /// Количество стоит между 37 и концом или маркером 3103. Жадный захват цифр отступает,
    /// пока 3103 не совпадёт с весом из 9 цифр: иначе вес читается как количество.
    /// </summary>
    private static readonly Regex Pattern = new(
        @"^02\d{14}37\d{1,8}(3103\d{9})?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool Is(string? code)
    {
        var text = (code ?? string.Empty).Trim();
        return text.Length > 0 && Pattern.IsMatch(text);
    }
}
