namespace Domain.GisMt;

/// <summary>
/// Код идентификации в той части, которую сравнивает Честный знак: разделитель GS и криптохвост
/// после него к коду не относятся, поэтому один и тот же товар не должен попасть в документ дважды
/// из-за хвоста в строке остатков.
/// </summary>
public static class GisMtCisCodes
{
    private static readonly char Gs = (char)29;
    private const string GsEscape = @"\u001d";

    public static string Normalize(string? cis)
    {
        var code = (cis ?? string.Empty).Trim();
        if (code.Length == 0)
            return string.Empty;

        code = code.Replace(GsEscape, Gs.ToString());

        if (code[0] == Gs)
            code = code[1..];

        var gs = code.IndexOf(Gs);
        return gs >= 0 ? code[..gs] : code;
    }
}
