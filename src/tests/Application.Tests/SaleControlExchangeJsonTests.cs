using Domain.Dto.FmuApiExchangeData;
using Shared.Json;

namespace Application.Tests;

public class SaleControlExchangeJsonTests
{
    [Fact]
    public async Task Снимок_без_полей_контроля_не_пишет_их_в_пакет()
    {
        var json = await JsonHelpers.SerializeAsync(new FmuApiSetting());

        Assert.DoesNotContain("checkMarkingRequiredByEan", json);
        Assert.DoesNotContain("recheckRequestedMarksEnabled", json);
        Assert.DoesNotContain("recheckRequestedMarksTime", json);
    }

    [Fact]
    public async Task Снимок_с_полями_контроля_пишет_имена_FMU_API()
    {
        var json = await JsonHelpers.SerializeAsync(new FmuApiSetting
        {
            SaleControl = new SaleControl
            {
                CheckMarkingRequiredByEan = false,
                RecheckRequestedMarksEnabled = true,
                RecheckRequestedMarksTime = new TimeOnly(11, 30)
            }
        });

        Assert.Contains("\"checkMarkingRequiredByEan\": false", json);
        Assert.Contains("\"recheckRequestedMarksEnabled\": true", json);
        Assert.Contains("\"recheckRequestedMarksTime\": \"11:30:00\"", json);
    }

    [Fact]
    public async Task Пакет_FMU_API_читает_поля_контроля()
    {
        var packet = await JsonHelpers.DeserializeAsync<FmuApiSetting>(
            """{ "SalesControl": { "checkMarkingRequiredByEan": false, "recheckRequestedMarksEnabled": true, "recheckRequestedMarksTime": "11:30:00" } }""");

        Assert.NotNull(packet);
        Assert.Equal(false, packet!.SaleControl.CheckMarkingRequiredByEan);
        Assert.Equal(true, packet.SaleControl.RecheckRequestedMarksEnabled);
        Assert.Equal(new TimeOnly(11, 30), packet.SaleControl.RecheckRequestedMarksTime);
    }
}
