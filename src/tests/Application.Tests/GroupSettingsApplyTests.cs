using Application.SettingsSchema;
using Domain.Dto.FmuApiExchangeData;
using Domain.Entitys.SettingsSchema;

namespace Application.Tests;

public class GroupSettingsApplyTests
{
    [Fact]
    public void Apply_копирует_HaveExpireDate()
    {
        var source = new FmuApiSetting { Version = 1 };
        var mappings = new List<GisMtProductMapping>
        {
            new()
            {
                AtolCode = 13,
                TrueApiGroupId = 8,
                Name = "Молочная продукция",
                HaveExpireDate = true,
                ForbidSaleByExpireDate = true
            }
        };

        var result = GroupSettingsApply.Apply(
            source,
            new HttpRequestTimeouts(),
            mappings,
            [],
            new SaleControlSettings());

        Assert.True(result.GisMtProductMappings.Single().HaveExpireDate);
        Assert.True(result.GisMtProductMappings.Single().ForbidSaleByExpireDate);
    }

    [Fact]
    public void Apply_накладывает_контроль_продаж_схемы()
    {
        var source = new FmuApiSetting
        {
            Version = 1,
            SaleControl = new SaleControl
            {
                BanSalesReturnedWares = true,
                CheckMarkingRequiredByEan = true
            }
        };
        var schema = new SaleControlSettings
        {
            CheckMarkingRequiredByEan = false,
            RecheckRequestedMarksEnabled = true,
            RecheckRequestedMarksTime = new TimeOnly(11, 30)
        };

        var result = GroupSettingsApply.Apply(
            source,
            new HttpRequestTimeouts(),
            [],
            [],
            schema);

        Assert.Equal(false, result.SaleControl.CheckMarkingRequiredByEan);
        Assert.Equal(true, result.SaleControl.RecheckRequestedMarksEnabled);
        Assert.Equal(new TimeOnly(11, 30), result.SaleControl.RecheckRequestedMarksTime);
        Assert.True(result.SaleControl.BanSalesReturnedWares);
    }
}
