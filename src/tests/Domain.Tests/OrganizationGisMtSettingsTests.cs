using Domain.GisMt;

namespace Domain.Tests;

public class OrganizationGisMtSettingsTests
{
    [Fact]
    public void Пустые_числа_и_время_становятся_значениями_по_умолчанию()
    {
        var settings = new OrganizationGisMtSettings
        {
            DocumentsPollIntervalMinutes = 0,
            DocumentsSyncDays = 0,
            MarkRetentionDays = 0,
            WriteOffTime = "",
            StockLoadTime = "25:99"
        };

        settings.Normalize();

        Assert.Equal(10, settings.DocumentsPollIntervalMinutes);
        Assert.Equal(1, settings.DocumentsSyncDays);
        Assert.Equal(365, settings.MarkRetentionDays);
        Assert.Equal("05:00", settings.WriteOffTime);
        Assert.Equal("01:00", settings.StockLoadTime);
        Assert.False(settings.AutoWriteOff);
        Assert.False(settings.SendWriteOff);
    }

    /// <summary>
    /// Загрузка УПД включена по умолчанию, а выключенную галку нормализация не возвращает обратно.
    /// </summary>
    [Fact]
    public void Загрузка_УПД_включена_по_умолчанию_и_не_сбрасывается()
    {
        var settings = new OrganizationGisMtSettings();
        Assert.True(settings.LoadDocuments);

        settings.LoadDocuments = false;
        settings.Normalize();

        Assert.False(settings.LoadDocuments);
    }
}
