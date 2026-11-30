using Application.GisMt.Services;
using Domain.Entitys.Organization;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public class GisMtStockLoadTests
{
    /// <summary>
    /// Поиск отдаёт только коды, поэтому сведения о марке берутся из cises/info: там GTIN и sGTIN.
    /// В product/info уходит только GTIN, которого каталог ещё не знает.
    /// </summary>
    [Fact]
    public async Task Остатки_берут_gtin_и_штрихкод_из_сведений_о_коде()
    {
        var client = SearchPage(
            """{"cis":"CIS000000000001","sgtin":"0461-1","emissionDate":"2026-11-01T10:00:00Z"}""",
            """{"cis":"CIS000000000002","sgtin":"0462-1","emissionDate":"2026-11-02T10:00:00Z"}""");

        client.CisInfoByCode["CIS000000000001"] = ("0461", "0461-1");
        client.CisInfoByCode["CIS000000000002"] = ("0462", "0462-1");

        var marks = new StubGisMtMarkRepository();
        var catalog = new StubGtinCatalogRepository("0461");
        var sut = CreateSut(client, marks, catalog);

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.MarksSaved);

        var saved = marks.SaveRangeCalls.SelectMany(call => call).ToList();
        Assert.Equal(2, saved.Count);
        Assert.All(saved, mark => Assert.Equal(GisMtStockLoadService.StockSource, mark.SourceDocumentId));
        Assert.Contains(saved, mark => mark.Gtin == "0461" && mark.SGtin == "0461-1");

        var asked = Assert.Single(client.ProductInfoCalls);
        Assert.Equal(["0462"], asked);

        var added = Assert.Single(catalog.Added);
        Assert.Equal("0462", added.Gtin);
        Assert.Equal("Товар 0462", added.Name);
    }

    /// <summary>
    /// cises/search листается по курсору: две страницы дают два запроса и обе пачки марок.
    /// </summary>
    [Fact]
    public async Task Поиск_идёт_по_всем_страницам()
    {
        var client = new StubGisMtTrueApiClient();
        client.CisesSearchPages.Add(
            """{"isLastPage":false,"result":[{"cis":"CIS000000000001","sgtin":"0461-1","emissionDate":"2026-11-01T10:00:00Z"}]}""");
        client.CisesSearchPages.Add(
            """{"isLastPage":true,"result":[{"cis":"CIS000000000002","sgtin":"0462-1","emissionDate":"2026-11-02T10:00:00Z"}]}""");
        client.CisInfoByCode["CIS000000000001"] = ("0461", "0461-1");
        client.CisInfoByCode["CIS000000000002"] = ("0462", "0462-1");

        var marks = new StubGisMtMarkRepository();
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.MarksSaved);
        Assert.Equal(2, client.CisesSearchCalls.Count);
    }

    /// <summary>
    /// Марки пишутся в gismt-marks.db. Текст ошибки не должен называть CouchDB.
    /// </summary>
    [Fact]
    public async Task Ошибка_записи_остатков_называет_файл_SQLite()
    {
        var client = SearchPage(
            """{"cis":"CIS000000000001","sgtin":"0461-1","emissionDate":"2026-11-01T10:00:00Z"}""");
        client.CisInfoByCode["CIS000000000001"] = ("0461", "0461-1");
        var marks = new StubGisMtMarkRepository { SaveRangeOk = false };
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        var error = result.IsFailure ? result.Error : result.Value.Error;
        Assert.Contains("SQLite", error);
        Assert.Contains("gismt-marks.db", error);
        Assert.DoesNotContain("CouchDB", error);
    }

    /// <summary>
    /// Отказ каталога GTIN не выглядит пустым каталогом: product/info не вызывается,
    /// марки этого прохода остаются записанными, а текст отказа попадает в отчёт.
    /// </summary>
    [Fact]
    public async Task Ошибка_каталога_не_вызывает_product_info()
    {
        var client = SearchPage(
            """{"cis":"CIS000000000001","sgtin":"0461-1","emissionDate":"2026-11-01T10:00:00Z"}""");
        client.CisInfoByCode["CIS000000000001"] = ("0461", "0461-1");

        var marks = new StubGisMtMarkRepository();
        var catalog = new StubGtinCatalogRepository
        {
            ReadError = "Не удалось прочитать каталог GTIN (gismt-marks.db)"
        };
        var sut = CreateSut(client, marks, catalog);

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.MarksSaved);
        Assert.Contains("каталог GTIN", result.Value.Error);
        Assert.Single(marks.SaveRangeCalls);
        Assert.Empty(client.ProductInfoCalls);
        Assert.Empty(catalog.Added);
    }

    /// <summary>
    /// Битый ответ cises/search не выглядит последней страницей: проход с ошибкой, сутки не закрываются.
    /// </summary>
    [Fact]
    public async Task Кривой_ответ_поиска_останавливает_загрузку()
    {
        var client = new StubGisMtTrueApiClient { CisesSearchJson = "не JSON" };
        var marks = new StubGisMtMarkRepository();
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.NotEmpty(result.Value.Error);
        Assert.False(GisMtSchedule.Stamp(result.Value.Error));
        Assert.Empty(marks.SaveRangeCalls);
        Assert.Empty(client.ProductInfoCalls);
    }

    /// <summary>
    /// Битый ответ cises/info не выглядит пустой пачкой: марки не пишутся, ошибка попадает в отчёт.
    /// </summary>
    [Fact]
    public async Task Кривой_ответ_cises_info_останавливает_загрузку()
    {
        var client = SearchPage(
            """{"cis":"CIS000000000001","sgtin":"0461-1","emissionDate":"2026-11-01T10:00:00Z"}""");
        client.CisInfoByCode["CIS000000000001"] = ("0461", "0461-1");
        client.CisesInfoBody = "не JSON";

        var marks = new StubGisMtMarkRepository();
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.NotEmpty(result.Value.Error);
        Assert.False(GisMtSchedule.Stamp(result.Value.Error));
        Assert.Empty(marks.SaveRangeCalls);
        Assert.Empty(client.ProductInfoCalls);
    }

    /// <summary>
    /// Пачка cises/info из одних errorCode — не пустой успех: сутки не закрываются, коды повторятся.
    /// </summary>
    [Fact]
    public async Task Пачка_из_одних_ошибок_не_закрывает_сутки()
    {
        var client = SearchPage(
            """{"cis":"CIS000000000001","sgtin":"0461-1","emissionDate":"2026-11-01T10:00:00Z"}""");
        client.CisInfoByCode["CIS000000000001"] = ("0461", "0461-1");
        client.CisesInfoBody = """[{"errorCode":"404","errorMessage":"не найден"}]""";

        var marks = new StubGisMtMarkRepository();
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.NotEmpty(result.Value.Error);
        Assert.False(GisMtSchedule.Stamp(result.Value.Error));
        Assert.Empty(marks.SaveRangeCalls);
    }

    /// <summary>
    /// Не-JSON от product/info — ошибка отчёта, а не пустой каталог: сутки не закрываются.
    /// </summary>
    [Fact]
    public async Task Кривой_ответ_product_info_идёт_в_ошибку_отчёта()
    {
        var client = SearchPage(
            """{"cis":"CIS000000000001","sgtin":"0461-1","emissionDate":"2026-11-01T10:00:00Z"}""");
        client.CisInfoByCode["CIS000000000001"] = ("0461", "0461-1");
        client.ProductInfoBody = "не JSON";

        var catalog = new StubGtinCatalogRepository();
        var sut = CreateSut(client, new StubGisMtMarkRepository(), catalog);

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.Contains("product/info", result.Value.Error);
        Assert.False(GisMtSchedule.Stamp(result.Value.Error));
        Assert.Single(client.ProductInfoCalls);
        Assert.Empty(catalog.Added);
    }

    /// <summary>
    /// Отказ HTTP по остаткам: в журнале короткий текст ошибки и полное тело ответа Честного знака.
    /// </summary>
    [Fact]
    public async Task Отказ_http_по_остаткам_пишет_тело_в_журнал()
    {
        var client = new StubGisMtTrueApiClient
        {
            CisesSearchError = "https://markirovka.crpt.ru/api/v4/true-api/cises/search вернул 500: {\"error\":\"boom\"}"
        };
        var requests = new StubGisMtRequestRepository();
        var sut = CreateSut(client, new StubGisMtMarkRepository(), new StubGtinCatalogRepository(), requests);

        var result = await sut.Load(Organization());

        var entry = Assert.Single(requests.Records, record => record.Method == "cises/search");
        Assert.Equal("/api/v4/true-api/cises/search вернул 500", entry.Error);
        Assert.Equal("{\"error\":\"boom\"}", entry.ResponseBody);

        Assert.Contains("cises/search вернул 500", result.Value.Error);
        Assert.DoesNotContain("boom", result.Value.Error);
    }

    /// <summary>
    /// Без сохранённых групп остатки не запрашиваются вовсе.
    /// </summary>
    [Fact]
    public async Task Без_групп_загрузка_остатков_возвращает_отказ()
    {
        var client = new StubGisMtTrueApiClient();
        var sut = CreateSut(client, new StubGisMtMarkRepository(), new StubGtinCatalogRepository());

        var organization = Organization();
        organization.GisMtProductGroups = [];

        var result = await sut.Load(organization);

        Assert.True(result.IsFailure);
        Assert.Contains("товарных групп", result.Error);
        Assert.Empty(client.CisesSearchCalls);
    }

    /// <summary>
    /// Отмена посреди прохода не закрывает день: пустая ошибка для воркера — успех.
    /// </summary>
    [Fact]
    public async Task Отмена_загрузки_остатков_не_пустой_успех()
    {
        var client = new StubGisMtTrueApiClient();
        var sut = CreateSut(client, new StubGisMtMarkRepository(), new StubGtinCatalogRepository());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var thrown = await Record.ExceptionAsync(() => sut.Load(Organization(), cancellationToken: cts.Token));

        Assert.IsType<OperationCanceledException>(thrown);
        Assert.Empty(client.CisesSearchCalls);
    }

    /// <summary>
    /// Списанная марка со статусом INTRODUCED в поиск не попадает как повод снять пометку:
    /// повторное сохранение INTRODUCED её оставляет. Отдельный cises/info снимает пометку,
    /// если Честный знак статус не сменил.
    /// </summary>
    [Fact]
    public async Task Списанная_марка_в_обороте_теряет_пометку()
    {
        var client = new StubGisMtTrueApiClient();
        var marks = new StubGisMtMarkRepository();
        marks.SoldIntroducedMarks.Add(SoldMark("cis-1", "milk"));
        var requests = new StubGisMtRequestRepository();
        var steps = new List<string>();
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository(), requests);

        var result = await sut.Load(Organization(), steps.Add);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.Error);
        Assert.Equal(1, result.Value.MarksSoldChecked);
        Assert.Equal(1, result.Value.MarksSoldCleared);
        var refresh = Assert.Single(marks.SoldRefreshes);
        Assert.Equal("id-cis-1", refresh.Id);
        Assert.True(refresh.ClearSold);
        Assert.Equal(GisMtStockLoadService.IntroducedStatus, refresh.Status);
        Assert.NotEqual(default, refresh.InfoLoadedAt);
        var entry = Assert.Single(requests.Records, record => record.Method == "cises/info");
        Assert.Contains("sold", entry.Parameters);
        Assert.Contains(steps, step => step.Contains("пометка снята 1"));
        Assert.Empty(marks.SaveRangeCalls);
    }

    /// <summary>
    /// Статус в Честном знаке уже другой: пишем его и пометку оставляем,
    /// иначе код снова попадёт в акт и получит отказ.
    /// </summary>
    [Fact]
    public async Task Сменившийся_статус_списанной_марки_пометку_оставляет()
    {
        var client = new StubGisMtTrueApiClient();
        client.CisStatusByCode["cis-1"] = "RETIRED";
        var marks = new StubGisMtMarkRepository();
        marks.SoldIntroducedMarks.Add(SoldMark("cis-1", "milk"));
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.Error);
        Assert.Equal(1, result.Value.MarksSoldChecked);
        Assert.Equal(0, result.Value.MarksSoldCleared);
        var refresh = Assert.Single(marks.SoldRefreshes);
        Assert.False(refresh.ClearSold);
        Assert.Equal("RETIRED", refresh.Status);
    }

    /// <summary>
    /// Выбытие от невладельца при статусе INTRODUCED — код уже не в обороте, пометку не снимаем.
    /// </summary>
    [Fact]
    public async Task Выбытие_списанной_марки_пометку_оставляет()
    {
        var client = new StubGisMtTrueApiClient();
        client.MarkWithdrawCodes.Add("cis-1");
        var marks = new StubGisMtMarkRepository();
        marks.SoldIntroducedMarks.Add(SoldMark("cis-1", "milk"));
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.Equal(0, result.Value.MarksSoldCleared);
        var refresh = Assert.Single(marks.SoldRefreshes);
        Assert.False(refresh.ClearSold);
    }

    /// <summary>
    /// Пустой статус и код, которого нет в ответе, пометку не трогают: Честный знак оборот не подтвердил.
    /// </summary>
    [Fact]
    public async Task Неподтверждённый_ответ_по_списанной_марке_пометку_не_трогает()
    {
        var client = new StubGisMtTrueApiClient
        {
            CisesInfoBody = """
                [{"cisInfo":{"cis":"cis-1","status":""}},{"cisInfo":{"cis":"other","status":"INTRODUCED"}}]
                """
        };
        var marks = new StubGisMtMarkRepository();
        marks.SoldIntroducedMarks.Add(SoldMark("cis-1", "milk"));
        marks.SoldIntroducedMarks.Add(SoldMark("cis-2", "milk"));
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.Error);
        Assert.True(GisMtSchedule.Stamp(result.Value.Error));
        Assert.Equal(2, result.Value.MarksSoldChecked);
        Assert.Equal(0, result.Value.MarksSoldCleared);
        Assert.Empty(marks.SoldRefreshes);
    }

    /// <summary>
    /// Отказ cises/info не снимает пометки и не закрывает сутки: следующий проход спросит снова.
    /// </summary>
    [Fact]
    public async Task Отказ_сверки_списанных_не_снимает_пометку()
    {
        var client = new StubGisMtTrueApiClient { CisesInfoBody = "не JSON" };
        var marks = new StubGisMtMarkRepository();
        marks.SoldIntroducedMarks.Add(SoldMark("cis-1", "milk"));
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.True(result.IsSuccess);
        Assert.Contains("cises/info", result.Value.Error);
        Assert.False(GisMtSchedule.Stamp(result.Value.Error));
        Assert.Empty(marks.SoldRefreshes);
        Assert.Equal(0, result.Value.MarksSoldCleared);
    }

    /// <summary>
    /// Пачки идут по товарной группе: у cises/info группа в параметре, чужая группа в ту же пачку не попадает.
    /// </summary>
    [Fact]
    public async Task Сверка_списанных_идёт_по_товарным_группам()
    {
        var client = new StubGisMtTrueApiClient();
        var marks = new StubGisMtMarkRepository();
        marks.SoldIntroducedMarks.Add(SoldMark("cis-1", "milk"));
        marks.SoldIntroducedMarks.Add(SoldMark("cis-2", "water"));
        var requests = new StubGisMtRequestRepository();
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository(), requests);

        var result = await sut.Load(Organization());

        Assert.Equal(2, result.Value.MarksSoldChecked);
        Assert.Equal(2, result.Value.MarksSoldCleared);
        var parameters = requests.Records
            .Where(record => record.Method == "cises/info")
            .Select(record => record.Parameters)
            .ToList();
        Assert.Equal(2, parameters.Count);
        Assert.Contains(parameters, text => text.Contains("pg=milk"));
        Assert.Contains(parameters, text => text.Contains("pg=water"));
    }

    /// <summary>
    /// Код, которого не было в поиске INTRODUCED, дочитывается отдельно.
    /// Новый статус пишется, пометка «списана» не ставится. Код из поиска второй раз не спрашивается.
    /// </summary>
    [Fact]
    public async Task Марка_вне_загрузки_получает_новый_статус_без_пометки()
    {
        var client = SearchPage(
            """{"cis":"CIS-IN","sgtin":"sg-in","emissionDate":"2026-11-01T10:00:00Z"}""");
        client.CisInfoByCode["CIS-IN"] = ("0461", "sg-in");
        client.CisStatusByCode["CIS-OUT"] = "WRITTEN_OFF";

        var marks = new StubGisMtMarkRepository();
        marks.UnsoldIntroducedMarks.Add(Outside("CIS-IN"));
        marks.UnsoldIntroducedMarks.Add(Outside("CIS-OUT"));
        var requests = new StubGisMtRequestRepository();
        var steps = new List<string>();
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository(), requests);

        var result = await sut.Load(Organization(), steps.Add);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.Error);
        Assert.Equal(1, result.Value.MarksMissedChecked);
        Assert.Equal(1, result.Value.MarksStatusChanged);
        var refresh = Assert.Single(marks.StatusRefreshes);
        Assert.Equal("id-CIS-OUT", refresh.Id);
        Assert.Equal("WRITTEN_OFF", refresh.Status);
        Assert.False(refresh.ClearSold);
        var entry = Assert.Single(requests.Records, record => record.Parameters.StartsWith("missed"));
        Assert.Contains("pg=milk", entry.Parameters);
        Assert.Contains(steps, step => step.Contains("статус сменён 1"));
    }

    /// <summary>
    /// Честный знак снова ответил INTRODUCED: срок и время загрузки обновляются, статус не считается сменённым.
    /// </summary>
    [Fact]
    public async Task Марка_вне_загрузки_в_обороте_меняет_только_время()
    {
        var client = new StubGisMtTrueApiClient();
        var marks = new StubGisMtMarkRepository();
        marks.UnsoldIntroducedMarks.Add(Outside("CIS-OUT"));
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.Equal(string.Empty, result.Value.Error);
        Assert.Equal(1, result.Value.MarksMissedChecked);
        Assert.Equal(0, result.Value.MarksStatusChanged);
        var refresh = Assert.Single(marks.StatusRefreshes);
        Assert.Equal(GisMtStockLoadService.IntroducedStatus, refresh.Status);
        Assert.NotEqual(default, refresh.InfoLoadedAt);
    }

    /// <summary>
    /// Выбытие от невладельца при статусе INTRODUCED тоже записывается, но строка статуса не меняется.
    /// </summary>
    [Fact]
    public async Task Выбытие_марки_вне_загрузки_статус_не_меняет()
    {
        var client = new StubGisMtTrueApiClient();
        client.MarkWithdrawCodes.Add("CIS-OUT");
        var marks = new StubGisMtMarkRepository();
        marks.UnsoldIntroducedMarks.Add(Outside("CIS-OUT"));
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.Equal(0, result.Value.MarksStatusChanged);
        var refresh = Assert.Single(marks.StatusRefreshes);
        Assert.Equal(GisMtStockLoadService.IntroducedStatus, refresh.Status);
        Assert.False(refresh.ClearSold);
    }

    /// <summary>
    /// Пустой статус и код не из ответа строку не меняют: Честный знак новый статус не подтвердил.
    /// </summary>
    [Fact]
    public async Task Неподтверждённая_дочитка_строку_не_меняет()
    {
        var empty = new StubGisMtTrueApiClient();
        empty.CisStatusByCode["CIS-EMPTY"] = "";
        var emptyMarks = new StubGisMtMarkRepository();
        emptyMarks.UnsoldIntroducedMarks.Add(Outside("CIS-EMPTY"));
        var emptyResult = await CreateSut(empty, emptyMarks, new StubGtinCatalogRepository()).Load(Organization());

        Assert.Equal(string.Empty, emptyResult.Value.Error);
        Assert.Equal(1, emptyResult.Value.MarksMissedChecked);
        Assert.Empty(emptyMarks.StatusRefreshes);

        var omitted = new StubGisMtTrueApiClient();
        omitted.CisesInfoOmit.Add("CIS-OUT");
        var omittedMarks = new StubGisMtMarkRepository();
        omittedMarks.UnsoldIntroducedMarks.Add(Outside("CIS-OUT"));
        var omittedResult = await CreateSut(omitted, omittedMarks, new StubGtinCatalogRepository()).Load(Organization());

        Assert.Equal(string.Empty, omittedResult.Value.Error);
        Assert.Equal(1, omittedResult.Value.MarksMissedChecked);
        Assert.Empty(omittedMarks.StatusRefreshes);
    }

    /// <summary>
    /// Отказ cises/info не переписывает статус и не закрывает сутки.
    /// </summary>
    [Fact]
    public async Task Отказ_дочитки_не_закрывает_сутки()
    {
        var client = new StubGisMtTrueApiClient { CisesInfoBody = "не JSON" };
        var marks = new StubGisMtMarkRepository();
        marks.UnsoldIntroducedMarks.Add(Outside("CIS-OUT"));
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository());

        var result = await sut.Load(Organization());

        Assert.Contains("cises/info", result.Value.Error);
        Assert.False(GisMtSchedule.Stamp(result.Value.Error));
        Assert.Empty(marks.StatusRefreshes);
        Assert.Equal(0, result.Value.MarksStatusChanged);
    }

    /// <summary>
    /// Сорвавшаяся группа не дочитывается: неполный поиск нельзя принять за выход всех марок из оборота.
    /// </summary>
    [Fact]
    public async Task Сбой_поиска_группы_не_дочитывает_её_марки()
    {
        var client = new StubGisMtTrueApiClient { CisesSearchJson = "не JSON" };
        var marks = new StubGisMtMarkRepository();
        marks.UnsoldIntroducedMarks.Add(Outside("CIS-OUT"));
        var requests = new StubGisMtRequestRepository();
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository(), requests);

        var result = await sut.Load(Organization());

        Assert.NotEmpty(result.Value.Error);
        Assert.DoesNotContain(requests.Records, record => record.Parameters.StartsWith("missed"));
        Assert.Empty(marks.StatusRefreshes);
        Assert.Equal(0, result.Value.MarksMissedChecked);
    }

    /// <summary>
    /// Списанные марки дочитывает отдельный проход. Здесь они второй раз не спрашиваются.
    /// </summary>
    [Fact]
    public async Task Списанная_марка_вне_загрузки_этим_проходом_не_спрашивается()
    {
        var client = new StubGisMtTrueApiClient();
        var marks = new StubGisMtMarkRepository();
        var sold = Outside("CIS-SOLD");
        sold.Sold = true;
        marks.UnsoldIntroducedMarks.Add(sold);
        marks.SoldIntroducedMarks.Add(sold);
        var requests = new StubGisMtRequestRepository();
        var sut = CreateSut(client, marks, new StubGtinCatalogRepository(), requests);

        await sut.Load(Organization());

        Assert.DoesNotContain(requests.Records, record => record.Parameters.StartsWith("missed"));
        Assert.Contains(requests.Records, record => record.Parameters.StartsWith("sold"));
    }

    /// <summary>
    /// Проход сообщает шаг по каждой группе: вкладка «Фоновые задачи» показывает,
    /// сколько марок уже загружено, пока проход идёт.
    /// </summary>
    [Fact]
    public async Task Загрузка_остатков_сообщает_шаг_по_группе()
    {
        var sut = CreateSut(
            new StubGisMtTrueApiClient(),
            new StubGisMtMarkRepository(),
            new StubGtinCatalogRepository());
        var steps = new List<string>();

        var result = await sut.Load(Organization(), steps.Add);

        Assert.True(result.IsSuccess);
        Assert.Contains("группа milk: марок 0", steps);
    }

    private static StubGisMtTrueApiClient SearchPage(params string[] items)
    {
        var client = new StubGisMtTrueApiClient();
        client.CisesSearchJson = $$"""{"isLastPage":true,"result":[{{string.Join(",", items)}}]}""";

        return client;
    }

    private static GisMtStockLoadService CreateSut(
        StubGisMtTrueApiClient client,
        StubGisMtMarkRepository marks,
        StubGtinCatalogRepository catalog,
        StubGisMtRequestRepository? requests = null)
    {
        var state = new StubApplicationState();
        state.Tokens["1234567890"] = "token";

        return new GisMtStockLoadService(
            client,
            marks,
            catalog,
            requests ?? new StubGisMtRequestRepository(),
            state,
            NullLogger<GisMtStockLoadService>.Instance);
    }

    private static GisMtMarkEntity Outside(string cis) => new()
    {
        Id = "id-" + cis,
        Cis = cis,
        SGtin = "sg-" + cis,
        ProductGroup = "milk",
        Status = GisMtStockLoadService.IntroducedStatus,
        Sold = false,
        OrganisationInn = "1234567890"
    };

    private static GisMtMarkEntity SoldMark(string cis, string group) => new()
    {
        Id = "id-" + cis,
        Cis = cis,
        SGtin = "sg-" + cis,
        ProductGroup = group,
        Status = GisMtStockLoadService.IntroducedStatus,
        Sold = true,
        OrganisationInn = "1234567890",
        ExpireDate = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    private static OrganizationEntity Organization() => new()
    {
        Id = "o1",
        Name = "Орг",
        Inn = "1234567890",
        GisMtProductGroups = [new() { Code = 8, Name = "milk", GroupName = "Молочная продукция" }]
    };
}
