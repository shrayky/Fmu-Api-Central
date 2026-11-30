using Domain.GisMt;
using Domain.GisMt.Entity;

namespace Domain.Tests;

public class GisMtExpiredReportTests
{
    [Fact]
    public void Краткий_отчёт_считает_марки_по_организации_и_группе()
    {
        var totals = GisMtExpiredReport.Totals(
        [
            Mark("7701", "milk", "s1"),
            Mark("7701", "milk", "s2"),
            Mark("7701", "water", "s3"),
            Mark("7702", "milk", "s4")
        ]);

        Assert.Equal(
            [("7701", "milk", 2), ("7701", "water", 1), ("7702", "milk", 1)],
            totals.Select(row => (row.OrganisationInn, row.ProductGroup, row.Count)).ToArray());
    }

    [Fact]
    public void Полный_отчёт_берёт_название_и_код_без_GTIN()
    {
        var lines = GisMtExpiredReport.Lines(
        [
            Mark("7701", "water", "sgtin-1", cis: "cis-1", name: "Вода", gtin: "04607031101148"),
            Mark("7701", "water", "", cis: "cis-only", name: "")
        ]);

        var named = Assert.Single(lines, line => line.Code == "sgtin-1");
        var codeOnly = Assert.Single(lines, line => line.Code == "cis-only");
        Assert.Equal("Вода", named.Name);
        Assert.Equal("", codeOnly.Name);
        Assert.DoesNotContain("04607031101148", named.Code + named.Name);
    }

    private static GisMtMarkEntity Mark(
        string inn,
        string group,
        string sgtin,
        string cis = "cis",
        string name = "",
        string gtin = "046") => new()
    {
        OrganisationInn = inn,
        ProductGroup = group,
        SGtin = sgtin,
        Cis = cis,
        ProductName = name,
        Gtin = gtin,
        ExpireDate = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
    };
}
