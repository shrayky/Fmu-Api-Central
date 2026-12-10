using Domain.GisMt;
using Domain.GisMt.Entity;

namespace Domain.Tests;

public class GisMtMarkRetentionTests
{
    /// <summary>
    /// Проданная марка вышла из оборота даже при статусе INTRODUCED.
    /// </summary>
    [Fact]
    public void Проданная_INTRODUCED_вне_оборота()
    {
        Assert.True(GisMtMarkRetention.OutOfCirculation(Mark("INTRODUCED", sold: true)));
    }

    /// <summary>
    /// RETIRED без продажи — выбытие по статусу.
    /// </summary>
    [Fact]
    public void RETIRED_без_Sold_вне_оборота()
    {
        Assert.True(GisMtMarkRetention.OutOfCirculation(Mark("RETIRED", sold: false)));
    }

    /// <summary>
    /// WRITTEN_OFF — выбытие по статусу.
    /// </summary>
    [Fact]
    public void WRITTEN_OFF_вне_оборота()
    {
        Assert.True(GisMtMarkRetention.OutOfCirculation(Mark("WRITTEN_OFF", sold: false)));
    }

    /// <summary>
    /// Просроченная INTRODUCED без продажи остаётся в обороте для акта списания.
    /// </summary>
    [Fact]
    public void Просроченная_INTRODUCED_в_обороте()
    {
        var mark = Mark("INTRODUCED", sold: false);
        mark.ExpireDate = DateTime.UtcNow.AddDays(-10);

        Assert.False(GisMtMarkRetention.OutOfCirculation(mark));
    }

    /// <summary>
    /// Пустой статус без продажи не считается выбытием.
    /// </summary>
    [Fact]
    public void Пустой_статус_без_Sold_в_обороте()
    {
        Assert.False(GisMtMarkRetention.OutOfCirculation(Mark(string.Empty, sold: false)));
    }

    /// <summary>
    /// Регистр и пробелы у статуса INTRODUCED не меняют критерий.
    /// </summary>
    [Theory]
    [InlineData("introduced")]
    [InlineData(" Introduced ")]
    public void Регистр_INTRODUCED_не_важен(string status)
    {
        Assert.False(GisMtMarkRetention.OutOfCirculation(Mark(status, sold: false)));
        Assert.True(GisMtMarkRetention.OutOfCirculation(Mark(status, sold: true)));
    }

    private static GisMtMarkEntity Mark(string status, bool sold) => new()
    {
        Status = status,
        Sold = sold
    };
}
