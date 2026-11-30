using Domain.GisMt;
using Domain.GisMt.Entity;

namespace Domain.Tests;

public class GisMtMarkFilterTests
{
    private static readonly DateTime UtcNow = new(2026, 11, 18, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Фильтр «просрочена и в обороте» оставляет только такую марку.
    /// </summary>
    [Fact]
    public void Просроченная_в_обороте_одна_из_трёх()
    {
        var expiredInCirculation = Mark("c1", "INTRODUCED", UtcNow.AddHours(-1));
        var freshInCirculation = Mark("c2", "INTRODUCED", UtcNow.AddDays(10));
        var expiredRetired = Mark("c3", "RETIRED", UtcNow.AddHours(-1));

        var matched = new[] { expiredInCirculation, freshInCirculation, expiredRetired }
            .Where(mark => GisMtMarkFilter.Match(mark, "yes", "yes", UtcNow))
            .ToList();

        Assert.Equal("c1", Assert.Single(matched).Cis);
    }

    /// <summary>
    /// Неизвестный каталогу GTIN показывается самим кодом, известный — названием.
    /// </summary>
    [Fact]
    public void Название_берётся_из_каталога()
    {
        var catalog = new[]
        {
            new GtinCatalogEntity { Id = "0461", Gtin = "0461", Name = "Молоко" }
        };

        Assert.Equal("Молоко", GisMtMarkFilter.Name("0461", catalog));
        Assert.Equal("0462", GisMtMarkFilter.Name("0462", catalog));
    }

    private static GisMtMarkEntity Mark(string cis, string status, DateTime expireDate) => new()
    {
        Id = cis,
        Cis = cis,
        SGtin = cis,
        Gtin = "0461",
        Status = status,
        ExpireDate = expireDate
    };
}
