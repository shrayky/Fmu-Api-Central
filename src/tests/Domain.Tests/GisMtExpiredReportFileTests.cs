using Domain.GisMt;

namespace Domain.Tests;

public class GisMtExpiredReportFileTests
{
    [Fact]
    public void Csv_одной_группы_содержит_шапку_и_не_содержит_GTIN()
    {
        var csv = GisMtExpiredReportFile.Csv(
            "Марки с истекшим сроком годности (полный)",
            "30.11.2026 15:40",
            "Фирма",
            "Вода",
            [
                new GisMtExpiredMarkRow
                {
                    Name = "Вода; \"газ\"",
                    Code = "sgtin-1",
                    ExpireDate = new DateTime(2026, 3, 10)
                }
            ]);

        Assert.StartsWith("Марки с истекшим сроком годности (полный)", csv);
        Assert.Contains("Дата формирования: 30.11.2026 15:40", csv);
        Assert.Contains("Организация: Фирма", csv);
        Assert.Contains("Товарная группа: Вода", csv);
        Assert.Contains("Организация;Товарная группа;Название;Код;Срок годности", csv);
        Assert.DoesNotContain("GTIN;", csv, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Фирма;Вода;\"Вода; \"\"газ\"\"\";sgtin-1;10.03.2026", csv);
    }
}
