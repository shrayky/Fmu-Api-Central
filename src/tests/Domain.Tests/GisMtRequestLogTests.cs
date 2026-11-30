using Domain.GisMt;

namespace Domain.Tests;

public class GisMtRequestLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(true, 1, false)]
    [InlineData(true, 1, true)]
    [InlineData(false, 7, false)]
    [InlineData(false, 7, true)]
    public void Ровно_срок_хранится_секундой_старше_удаляется(bool completed, int days, bool plusSecond)
    {
        var createdAt = Now.AddDays(-days).AddSeconds(plusSecond ? -1 : 0).ToUnixTimeSeconds();
        var request = new GisMtRequestEntity { Completed = completed, CreatedAt = createdAt };

        Assert.Equal(plusSecond, GisMtRequestRetention.Expired(request, Now));
    }

    [Fact]
    public void Успешный_запрос_уходит_раньше_ошибочного()
    {
        var createdAt = Now.AddDays(-2).ToUnixTimeSeconds();

        Assert.True(GisMtRequestRetention.Expired(new GisMtRequestEntity { Completed = true, CreatedAt = createdAt }, Now));
        Assert.False(GisMtRequestRetention.Expired(new GisMtRequestEntity { Completed = false, CreatedAt = createdAt }, Now));
    }

    [Fact]
    public void Запись_журнала_хранит_тело_ответа_и_признак_ошибки()
    {
        var request = GisMtRequestEntity.From(
            "doc/list",
            "{\"productGroup\":\"milk\"}",
            "org-1",
            completed: true,
            error: "",
            requestBody: "{\"pg\":[]}",
            responseBody: "{\"result\":[]}",
            Now);

        Assert.Equal(32, request.Id.Length);
        Assert.Equal("doc/list", request.Method);
        Assert.Equal("org-1", request.OrganizationId);
        Assert.Equal(Now.ToUnixTimeSeconds(), request.CreatedAt);
        Assert.True(request.HasResponse);
        Assert.Equal("{\"result\":[]}", request.ResponseBody);
        Assert.True(request.Completed);
    }
}
