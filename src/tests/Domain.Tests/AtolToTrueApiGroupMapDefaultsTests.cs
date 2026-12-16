using Domain.Entitys.SettingsSchema;

namespace Domain.Tests;

public class AtolToTrueApiGroupMapDefaultsTests
{
    private static readonly int[] ExpireDateGroups =
    [
        TrueApiGroup.Milk,
        TrueApiGroup.Water,
        TrueApiGroup.Beer,
        TrueApiGroup.Petfood,
        TrueApiGroup.Seafood,
        TrueApiGroup.Meat,
        TrueApiGroup.Conserve,
        TrueApiGroup.Vegetableoil,
        TrueApiGroup.Grocery,
        TrueApiGroup.Sweets
    ];

    [Theory]
    [InlineData(3, true)]
    [InlineData(12, true)]
    [InlineData(16, true)]
    [InlineData(8, false)]
    [InlineData(1, false)]
    public void DefaultCheckSmp_для_групп_ЕМЦ(int trueApiGroupId, bool expected)
        => Assert.Equal(expected, AtolToTrueApiGroupMap.DefaultCheckSmp(trueApiGroupId));

    [Theory]
    [InlineData(3, true)]
    [InlineData(12, false)]
    [InlineData(16, false)]
    [InlineData(8, false)]
    public void DefaultCheckMrp_только_табак(int trueApiGroupId, bool expected)
        => Assert.Equal(expected, AtolToTrueApiGroupMap.DefaultCheckMrp(trueApiGroupId));

    [Theory]
    [InlineData(8, true)]
    [InlineData(13, true)]
    [InlineData(15, true)]
    [InlineData(20, true)]
    [InlineData(21, true)]
    [InlineData(25, true)]
    [InlineData(32, true)]
    [InlineData(33, true)]
    [InlineData(37, true)]
    [InlineData(45, true)]
    [InlineData(3, false)]
    [InlineData(12, false)]
    [InlineData(16, false)]
    [InlineData(19, false)]
    public void DefaultHaveExpireDate_для_групп_со_сроком(int trueApiGroupId, bool expected)
        => Assert.Equal(expected, AtolToTrueApiGroupMap.DefaultHaveExpireDate(trueApiGroupId));

    [Theory]
    [InlineData(8, true)]
    [InlineData(13, true)]
    [InlineData(15, true)]
    [InlineData(20, true)]
    [InlineData(21, true)]
    [InlineData(25, true)]
    [InlineData(32, true)]
    [InlineData(33, true)]
    [InlineData(37, true)]
    [InlineData(45, true)]
    [InlineData(3, false)]
    [InlineData(19, false)]
    public void DefaultForbidSaleByExpireDate_совпадает_с_HaveExpireDate(int trueApiGroupId, bool expected)
        => Assert.Equal(expected, AtolToTrueApiGroupMap.DefaultForbidSaleByExpireDate(trueApiGroupId));

    [Fact]
    public void Create_проставляет_флажки_по_дефолтам()
    {
        var otp = AtolToTrueApiGroupMap.Create(12, TrueApiGroup.Otp, "OTP");
        Assert.True(otp.CheckSmp);
        Assert.False(otp.CheckMrp);
        Assert.False(otp.HaveExpireDate);
        Assert.False(otp.ForbidSaleByExpireDate);

        var milk = AtolToTrueApiGroupMap.Create(13, TrueApiGroup.Milk, "Молоко");
        Assert.False(milk.CheckSmp);
        Assert.False(milk.CheckMrp);
        Assert.True(milk.HaveExpireDate);
        Assert.True(milk.ForbidSaleByExpireDate);

        var tobacco = AtolToTrueApiGroupMap.Create(4, TrueApiGroup.Tobaco, "Табак");
        Assert.True(tobacco.CheckSmp);
        Assert.True(tobacco.CheckMrp);
    }

    [Fact]
    public void Defaults_содержат_актуальные_флажки_для_всех_групп_со_сроком()
    {
        var byTrueApi = AtolToTrueApiGroupMap.Defaults.Values
            .GroupBy(item => item.TrueApiGroupId)
            .ToDictionary(group => group.Key, group => group.First());

        foreach (var groupId in ExpireDateGroups)
        {
            Assert.True(byTrueApi.ContainsKey(groupId), $"Нет маппинга для ЧЗ {groupId}");
            Assert.True(byTrueApi[groupId].HaveExpireDate, $"HaveExpireDate для ЧЗ {groupId}");
            Assert.True(byTrueApi[groupId].ForbidSaleByExpireDate, $"ForbidSaleByExpireDate для ЧЗ {groupId}");
        }

        var otp = AtolToTrueApiGroupMap.Defaults[12];
        Assert.True(otp.CheckSmp);
        Assert.False(otp.CheckMrp);
    }
}
