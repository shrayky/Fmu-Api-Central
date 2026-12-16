using Domain.Configuration.Options;

namespace Domain.Tests;

public class ServerSettingsGisMtIntervalTests
{
    /// <summary>
    /// По умолчанию поле адреса на входе доступно — иначе на WebApp:2580 некуда войти.
    /// </summary>
    [Fact]
    public void Вход_на_другой_сервер_по_умолчанию_разрешён()
    {
        Assert.True(new ServerSettings().AllowDifferentServersAuth);
    }

    /// <summary>
    /// Ноль в сохранённых настройках не должен останавливать опрос товарных групп: он считается 60.
    /// </summary>
    [Theory]
    [InlineData(0, 60)]
    [InlineData(-5, 60)]
    [InlineData(15, 15)]
    public void Интервал_групп_меньше_минуты_становится_часом(int stored, int expected)
    {
        var settings = new ServerSettings { ProductGroupsIntervalMinutes = stored };

        Assert.Equal(expected, settings.GroupsInterval());
    }

    /// <summary>
    /// Ноль в сроках хранения журнала не должен стирать записи сразу: успех — сутки, ошибка — семь суток.
    /// </summary>
    [Fact]
    public void Сроки_хранения_журнала_меньше_суток_становятся_умолчаниями()
    {
        var settings = new ServerSettings
        {
            GisMtRequestRetentionDays = 0,
            GisMtFailedRequestRetentionDays = 0
        };

        Assert.Equal(TimeSpan.FromDays(1), settings.RequestRetention());
        Assert.Equal(TimeSpan.FromDays(7), settings.FailedRequestRetention());

        settings.GisMtRequestRetentionDays = 3;
        settings.GisMtFailedRequestRetentionDays = 30;

        Assert.Equal(TimeSpan.FromDays(3), settings.RequestRetention());
        Assert.Equal(TimeSpan.FromDays(30), settings.FailedRequestRetention());
    }

    /// <summary>
    /// Ноль в размере акта не должен собирать пустой документ: он считается 10000.
    /// </summary>
    [Theory]
    [InlineData(0, 10000)]
    [InlineData(-1, 10000)]
    [InlineData(2, 2)]
    public void Размер_акта_меньше_единицы_становится_десятью_тысячами(int stored, int expected)
    {
        var settings = new ServerSettings { GisMtReceiptLines = stored };

        Assert.Equal(expected, settings.ReceiptLines());
    }

    /// <summary>
    /// Таймаут True API: ноль и меньше — 180 секунд, больше часа — час.
    /// </summary>
    [Theory]
    [InlineData(0, 180)]
    [InlineData(-5, 180)]
    [InlineData(240, 240)]
    [InlineData(999999, 3600)]
    public void Таймаут_true_api_нормализуется(int stored, int expected)
    {
        var settings = new ServerSettings { GisMtTrueApiTimeoutSeconds = stored };

        Assert.Equal(TimeSpan.FromSeconds(expected), settings.TrueApiTimeout());
    }

    /// <summary>
    /// Таймаут токена: ноль и меньше — 30 секунд, больше часа — час.
    /// </summary>
    [Theory]
    [InlineData(0, 30)]
    [InlineData(-1, 30)]
    [InlineData(45, 45)]
    [InlineData(999999, 3600)]
    public void Таймаут_токена_нормализуется(int stored, int expected)
    {
        var settings = new ServerSettings { GisMtTokenTimeoutSeconds = stored };

        Assert.Equal(TimeSpan.FromSeconds(expected), settings.TokenTimeout());
    }
}
