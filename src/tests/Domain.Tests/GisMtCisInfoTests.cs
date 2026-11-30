using Domain.GisMt;

namespace Domain.Tests;

public class GisMtCisInfoTests
{
    /// <summary>
    /// В обороте считается только код со статусом `INTRODUCED`: выбывший, нанесённый и проданный
    /// не владельцем Честный знак в документе не примет.
    /// </summary>
    [Theory]
    [InlineData("INTRODUCED", false, true)]
    [InlineData("introduced", false, true)]
    [InlineData("WITHDRAWN", false, false)]
    [InlineData("RETIRED", false, false)]
    [InlineData("APPLIED", false, false)]
    [InlineData("INTRODUCED", true, false)]
    public void В_обороте_только_введённый_и_не_проданный(string status, bool markWithdraw, bool expected)
    {
        var info = new GisMtCisInfo { Status = status, MarkWithdraw = markWithdraw };

        Assert.Equal(expected, info.InCirculation);
    }

    /// <summary>
    /// Пустой статус не даёт права считать код выбывшим: Честный знак такой ответ не подтвердил.
    /// </summary>
    [Fact]
    public void Пустой_статус_не_считается_выбытием()
    {
        Assert.True(new GisMtCisInfo().InCirculation);
    }
}
