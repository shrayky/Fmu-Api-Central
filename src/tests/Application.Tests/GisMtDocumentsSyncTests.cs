using Application.GisMt.Services;
using CSharpFunctionalExtensions;
using Domain.Entitys.Organization;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Domain.GisMt.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public class GisMtDocumentsSyncTests
{
    private static readonly DateTime UtcNow = new(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Номер, который уже лежит в базе, пропускается: doc/info и cises/info по нему не делаются.
    /// 1001 код нового документа уходит в cises/info двумя пачками.
    /// </summary>
    [Fact]
    public async Task Уже_загруженный_документ_пропускается_и_коды_идут_пачками()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """
            {"results":[
              {"number":"A","input":true,"type":"UNIVERSAL_TRANSFER_DOCUMENT","status":"WAIT_ACCEPTANCE","senderInn":"111","receiverInn":"1234567890","productGroup":"milk","docDate":"2026-11-17T10:00:00Z"},
              {"number":"B","input":true,"type":"UNIVERSAL_TRANSFER_DOCUMENT","status":"WAIT_ACCEPTANCE","senderInn":"111","receiverInn":"1234567890","productGroup":"milk","docDate":"2026-11-17T11:00:00Z"}
            ],"nextPage":false}
            """
        };
        client.CisesByDocument["B"] = Enumerable
            .Range(0, 1001)
            .Select(index => $"CIS{index:D5}0000000000")
            .ToList();

        var documents = new StubGisMtDocumentRepository();
        documents.Saved.Add(new Domain.GisMt.Entity.GisMtDocumentEntity
        {
            Id = "A",
            Number = "A",
            Body = """{"number":"A"}"""
        });
        var marks = new StubGisMtMarkRepository();
        var requests = new StubGisMtRequestRepository();
        var sut = CreateSut(client, documents, marks, requests);

        var result = await sut.Sync(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.DocumentsLoaded);
        Assert.Equal(1001, result.Value.MarksSaved);

        var saved = Assert.Single(documents.Saved, document => document.Number == "B");
        Assert.Equal(1001, saved.MarksCount);
        Assert.Contains("cisesList", saved.Body);

        Assert.Equal(["B"], client.DocumentInfoCalls);
        Assert.Equal([1000, 1], client.CisesInfoBatches);
        Assert.Equal(1001, marks.SaveRangeCalls.Sum(call => call.Count));
        Assert.NotEmpty(requests.Records);
    }

    /// <summary>
    /// Без сохранённых товарных групп проход не делает ни одного запроса.
    /// </summary>
    [Fact]
    public async Task Без_групп_проход_возвращает_отказ()
    {
        var client = new StubGisMtTrueApiClient();
        var sut = CreateSut(
            client,
            new StubGisMtDocumentRepository(),
            new StubGisMtMarkRepository(),
            new StubGisMtRequestRepository());

        var organization = Organization();
        organization.GisMtProductGroups = [];

        var result = await sut.Sync(organization, UtcNow);

        Assert.True(result.IsFailure);
        Assert.Contains("товарных групп", result.Error);
        Assert.Equal(0, client.ParticipantsCalls);
        Assert.Empty(client.DocumentListCalls);
    }

    /// <summary>
    /// Пустое или битое тело doc/list — ошибка прохода, а не пустая страница документов.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("{}")]
    [InlineData("""{"nextPage":false}""")]
    public async Task Ошибка_списка_документов_попадает_в_отчёт(string body)
    {
        var client = new StubGisMtTrueApiClient { DocumentListJson = body };
        var sut = CreateSut(
            client,
            new StubGisMtDocumentRepository(),
            new StubGisMtMarkRepository(),
            new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.DocumentsLoaded);
        Assert.NotEmpty(result.Value.Error);
        Assert.False(GisMtSchedule.Stamp(result.Value.Error));
    }

    /// <summary>
    /// Ошибка списка первой группы останавливает проход: вторая группа не запрашивается.
    /// </summary>
    [Fact]
    public async Task Ошибка_первой_группы_не_запрашивает_вторую()
    {
        var client = new StubGisMtTrueApiClient();
        client.DocumentListErrors["milk"] = "список недоступен";
        var documents = new StubGisMtDocumentRepository();
        var sut = CreateSut(client, documents, new StubGisMtMarkRepository(), new StubGisMtRequestRepository());
        var organization = Organization();
        organization.GisMtProductGroups =
        [
            new GisMtConnectedProductGroup { Code = 8, Name = "milk", GroupName = "Молочная продукция" },
            new GisMtConnectedProductGroup { Code = 13, Name = "water", GroupName = "Вода" }
        ];

        var result = await sut.Sync(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(["milk"], client.DocumentListCalls);
        Assert.DoesNotContain(documents.Saved, document => document.ProductGroup == "water");
    }

    /// <summary>
    /// Очистка вызывается с ИНН организации и не удаляет чужие марки из пачки.
    /// </summary>
    [Fact]
    public async Task Очистка_удаляет_только_свой_ИНН()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """{"results":[],"nextPage":false}"""
        };
        var marks = new StubGisMtMarkRepository();
        var own = new GisMtMarkEntity { Id = "own", OrganisationInn = "1234567890", Sold = true, SGtin = "own" };
        var foreign = new GisMtMarkEntity { Id = "foreign", OrganisationInn = "0000", Sold = true, SGtin = "foreign" };
        await marks.Save(own);
        await marks.Save(foreign);
        marks.CleanupCandidates.Add(own);
        marks.CleanupCandidates.Add(foreign);
        var sut = CreateSut(client, new StubGisMtDocumentRepository(), marks, new StubGisMtRequestRepository());

        await sut.Sync(Organization(), UtcNow);

        Assert.Equal("1234567890", marks.CleanupInn);
        Assert.False(marks.Store.ContainsKey("own"));
        Assert.True(marks.Store.ContainsKey("foreign"));
    }

    /// <summary>
    /// Просроченная INTRODUCED остаётся для акта списания; удаляется только вышедшая из оборота.
    /// </summary>
    [Fact]
    public async Task Очистка_не_удаляет_просроченную_в_обороте()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """{"results":[],"nextPage":false}"""
        };
        var marks = new StubGisMtMarkRepository();
        var expiredInCirculation = new GisMtMarkEntity
        {
            Id = "expired",
            OrganisationInn = "1234567890",
            Status = GisMtMarkFilter.IntroducedStatus,
            Sold = false,
            ExpireDate = UtcNow.AddDays(-10),
            SGtin = "expired"
        };
        var sold = new GisMtMarkEntity
        {
            Id = "sold",
            OrganisationInn = "1234567890",
            Status = GisMtMarkFilter.IntroducedStatus,
            Sold = true,
            SGtin = "sold"
        };
        await marks.Save(expiredInCirculation);
        await marks.Save(sold);
        marks.CleanupCandidates.Add(expiredInCirculation);
        marks.CleanupCandidates.Add(sold);
        var sut = CreateSut(client, new StubGisMtDocumentRepository(), marks, new StubGisMtRequestRepository());

        await sut.Sync(Organization(), UtcNow);

        Assert.True(marks.Store.ContainsKey("expired"));
        Assert.False(marks.Store.ContainsKey("sold"));
        Assert.Equal(1, marks.DeleteCalls);
    }

    /// <summary>
    /// Пачка только из просроченных в обороте — удалять нечего, проход успешен.
    /// </summary>
    [Fact]
    public async Task Очистка_только_просроченных_в_обороте_успешна_без_удалений()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """{"results":[],"nextPage":false}"""
        };
        var marks = new StubGisMtMarkRepository();
        marks.CleanupCandidates.Add(new GisMtMarkEntity
        {
            Id = "expired",
            OrganisationInn = "1234567890",
            Status = GisMtMarkFilter.IntroducedStatus,
            Sold = false,
            ExpireDate = UtcNow.AddDays(-10),
            SGtin = "expired"
        });
        var sut = CreateSut(client, new StubGisMtDocumentRepository(), marks, new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.Error);
        Assert.Equal(0, marks.DeleteCalls);
    }

    /// <summary>
    /// Сбой Delete — ошибка прохода. Повтор той же полной пачки зациклил бы очистку.
    /// </summary>
    [Fact]
    public async Task Ошибка_удаления_останавливает_очистку()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """{"results":[],"nextPage":false}"""
        };
        var marks = new StubGisMtMarkRepository { DeleteFails = true };
        for (var index = 0; index < GisMtDocumentsSyncService.CleanupBatch; index++)
        {
            marks.CleanupCandidates.Add(new GisMtMarkEntity
            {
                Id = "m" + index,
                OrganisationInn = "1234567890",
                Sold = true,
                SGtin = "s" + index
            });
        }

        var sut = CreateSut(client, new StubGisMtDocumentRepository(), marks, new StubGisMtRequestRepository());
        var result = await sut.Sync(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Contains("удал", result.Value.Error);
        Assert.Equal(1, marks.DeleteCalls);
        Assert.Equal(1, marks.CleanupReads);
    }

    /// <summary>
    /// Ошибка записи остатков относится к файлу марок, не к CouchDB документов.
    /// </summary>
    [Fact]
    public async Task Ошибка_записи_марок_называет_файл_SQLite()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """
            {"results":[
              {"number":"B","input":true,"type":"UNIVERSAL_TRANSFER_DOCUMENT","status":"CHECKED_OK","senderInn":"111","receiverInn":"1234567890","productGroup":"milk","docDate":"2026-11-17T10:00:00Z"}
            ],"nextPage":false}
            """
        };
        client.CisesByDocument["B"] = ["CIS000000000000000"];
        var marks = new StubGisMtMarkRepository { SaveRangeOk = false };
        var sut = CreateSut(client, new StubGisMtDocumentRepository(), marks, new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        var error = result.IsFailure ? result.Error : result.Value.Error;
        Assert.Contains("gismt-marks.db", error);
        Assert.DoesNotContain("CouchDB", error);
    }

    /// <summary>
    /// Отмена посреди пачки не должна закрыть день: пустая ошибка для воркера — успех.
    /// </summary>
    [Fact]
    public async Task Отмена_очистки_не_считается_успехом()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """{"results":[],"nextPage":false}"""
        };
        var marks = new StubGisMtMarkRepository();
        marks.CleanupCandidates.Add(new GisMtMarkEntity
        {
            Id = "own",
            OrganisationInn = "1234567890",
            Sold = true,
            SGtin = "own"
        });
        using var cts = new CancellationTokenSource();
        marks.OnCleanupRead = () => cts.Cancel();
        var sut = CreateSut(client, new StubGisMtDocumentRepository(), marks, new StubGisMtRequestRepository());

        Exception? thrown = null;
        Result<GisMtSyncReport>? result = null;
        try
        {
            result = await sut.Sync(Organization(), UtcNow, cancellationToken: cts.Token);
        }
        catch (OperationCanceledException ex)
        {
            thrown = ex;
        }

        if (thrown is not null)
        {
            Assert.IsType<OperationCanceledException>(thrown);
            Assert.Equal(0, marks.DeleteCalls);
            return;
        }

        var error = result!.Value.IsFailure ? result.Value.Error : result.Value.Value.Error;
        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.False(GisMtSchedule.Stamp(error));
        Assert.Equal(0, marks.DeleteCalls);
    }

    /// <summary>
    /// Сбой отбора кандидатов не выглядит как пустая очистка: воркер не закрывает день.
    /// </summary>
    [Fact]
    public async Task Ошибка_чтения_кандидатов_очистки_не_закрывает_день()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """{"results":[],"nextPage":false}"""
        };
        var marks = new StubGisMtMarkRepository
        {
            CleanupError = "Не удалось отобрать марки для очистки"
        };
        var sut = CreateSut(client, new StubGisMtDocumentRepository(), marks, new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        var error = result.IsFailure ? result.Error : result.Value.Error;
        Assert.Contains("Не удалось отобрать марки для очистки", error);
        Assert.False(GisMtSchedule.Stamp(error));
    }

    /// <summary>
    /// Сбой чтения уже сохранённого номера не запускает повторную загрузку и не закрывает день.
    /// </summary>
    [Fact]
    public async Task Ошибка_чтения_документа_останавливает_проход()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """
            {"results":[
              {"number":"B","input":true,"type":"UNIVERSAL_TRANSFER_DOCUMENT","status":"CHECKED_OK","senderInn":"111","receiverInn":"1234567890","productGroup":"milk","docDate":"2026-11-17T10:00:00Z"}
            ],"nextPage":false}
            """
        };
        var documents = new StubGisMtDocumentRepository { GetError = "БД недоступна сейчас" };
        var sut = CreateSut(client, documents, new StubGisMtMarkRepository(), new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        var error = result.IsFailure ? result.Error : result.Value.Error;
        Assert.Contains("БД недоступна сейчас", error);
        Assert.Empty(client.DocumentInfoCalls);
        Assert.False(GisMtSchedule.Stamp(error));
    }

    /// <summary>
    /// Документ, сохранённый до появления тела, перезагружается: иначе карточку нечем открыть.
    /// </summary>
    [Fact]
    public async Task Документ_без_тела_загружается_заново()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """
            {"results":[
              {"number":"C","input":true,"type":"UNIVERSAL_TRANSFER_DOCUMENT","status":"CHECKED_OK","senderInn":"111","receiverInn":"1234567890","productGroup":"milk","docDate":"2026-11-17T10:00:00Z"}
            ],"nextPage":false}
            """
        };
        client.CisesByDocument["C"] = ["CIS0000000000001"];

        var documents = new StubGisMtDocumentRepository();
        documents.Saved.Add(new Domain.GisMt.Entity.GisMtDocumentEntity { Id = "C", Number = "C" });
        var sut = CreateSut(client, documents, new StubGisMtMarkRepository(), new StubGisMtRequestRepository());

        await sut.Sync(Organization(), UtcNow);

        Assert.Contains("C", client.DocumentInfoCalls);
        Assert.Contains(documents.Saved, document => document.Number == "C" && document.Body.Length > 0);
    }

    /// <summary>
    /// Битое cises/info не сохраняет УПД без марок: ошибка прохода, документ не записан.
    /// </summary>
    [Fact]
    public async Task Кривой_cises_info_не_сохраняет_документ()
    {
        var client = new StubGisMtTrueApiClient
        {
            DocumentListJson = """
            {"results":[
              {"number":"B","input":true,"type":"UNIVERSAL_TRANSFER_DOCUMENT","status":"CHECKED_OK","senderInn":"111","receiverInn":"1234567890","productGroup":"milk","docDate":"2026-11-17T10:00:00Z"}
            ],"nextPage":false}
            """
        };
        client.CisesByDocument["B"] = ["CIS000000000000001"];
        client.CisesInfoBody = "не JSON";
        var documents = new StubGisMtDocumentRepository();
        var marks = new StubGisMtMarkRepository();
        var sut = CreateSut(client, documents, marks, new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        var error = result.IsFailure ? result.Error : result.Value.Error;
        Assert.NotEmpty(error);
        Assert.False(GisMtSchedule.Stamp(error));
        Assert.DoesNotContain(documents.Saved, document => document.Number == "B");
        Assert.Empty(marks.SaveRangeCalls);
    }

    /// <summary>
    /// Отказ HTTP кладёт тело Честного знака в журнал отдельным полем: обрезка ошибки до 300 символов
    /// не должна оставлять от него огрызок.
    /// </summary>
    [Fact]
    public async Task Отказ_http_кладёт_тело_ответа_в_журнал_отдельно()
    {
        var client = new StubGisMtTrueApiClient();
        client.DocumentListErrors["milk"] =
            "https://markirovka.crpt.ru/api/v4/true-api/doc/list?pg=milk вернул 500: {\"error\":\"boom\"}";
        var requests = new StubGisMtRequestRepository();
        var sut = CreateSut(client, new StubGisMtDocumentRepository(), new StubGisMtMarkRepository(), requests);

        var result = await sut.Sync(Organization(), UtcNow);

        var entry = Assert.Single(requests.Records, record => record.Method == "doc/list");
        Assert.Equal("/api/v4/true-api/doc/list вернул 500", entry.Error);
        Assert.Equal("{\"error\":\"boom\"}", entry.ResponseBody);

        // В отчёт и строку фоновой задачи идёт тот же короткий текст, без тела ответа.
        var error = result.IsFailure ? result.Error : result.Value.Error;
        Assert.Contains("doc/list вернул 500", error);
        Assert.DoesNotContain("boom", error);
    }

    /// <summary>
    /// Пустое или не-JSON тело doc/info — отказ прохода: документ без марок не сохраняется, иначе
    /// следующий проход увидит номер с телом и уже не перечитает его.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("не JSON")]
    public async Task Битый_doc_info_не_сохраняет_документ(string body)
    {
        var client = Document("B");
        client.Documents["B"] = body;
        var documents = new StubGisMtDocumentRepository();
        var marks = new StubGisMtMarkRepository();
        var sut = CreateSut(client, documents, marks, new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        var error = result.IsFailure ? result.Error : result.Value.Error;
        Assert.Contains("doc/info", error);
        Assert.False(GisMtSchedule.Stamp(error));
        Assert.DoesNotContain(documents.Saved, document => document.Number == "B");
        Assert.Empty(marks.SaveRangeCalls);
        Assert.Empty(client.CisesInfoBatches);
    }

    /// <summary>
    /// Разобранный JSON без кодов по-прежнему сохраняется: это не битое тело.
    /// </summary>
    [Fact]
    public async Task Документ_без_кодов_сохраняется()
    {
        var body = """{"number":"B","cisesList":[]}""";
        var client = Document("B");
        client.Documents["B"] = body;
        var documents = new StubGisMtDocumentRepository();
        var sut = CreateSut(client, documents, new StubGisMtMarkRepository(), new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        var document = Assert.Single(documents.Saved, saved => saved.Number == "B");
        Assert.Equal(0, document.MarksCount);
        Assert.Equal(body, document.Body);
        Assert.Empty(client.CisesInfoBatches);
    }

    /// <summary>
    /// НомУпак объёмно-сортового учёта — не КИ. cises/info отвечает 404 на всю пачку,
    /// поэтому такой код не запрашивается, а УПД сохраняется.
    /// </summary>
    [Fact]
    public async Task Код_ОСУ_не_запрашивается_и_документ_сохраняется()
    {
        var client = Document("B");
        client.CisesByDocument["B"] =
        [
            "020462711280010437263103000120146",
            "020462711280043237113103000046336",
            "020462711280278837373103000096342"
        ];
        var documents = new StubGisMtDocumentRepository();
        var marks = new StubGisMtMarkRepository();
        var sut = CreateSut(client, documents, marks, new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.Error);
        var document = Assert.Single(documents.Saved, saved => saved.Number == "B");
        Assert.Equal(0, document.MarksCount);
        Assert.Empty(client.CisesInfoBatches);
        Assert.Empty(marks.SaveRangeCalls);
    }

    /// <summary>
    /// Рядом с КИ код ОСУ в cises/info не уходит: Честный знак отклонил бы всю пачку.
    /// </summary>
    [Fact]
    public async Task В_пачке_с_КИ_код_ОСУ_не_запрашивается()
    {
        const string cis = "0104607015490015215SKY";
        var client = Document("B");
        client.CisesByDocument["B"] =
        [
            cis,
            "020462711280010437263103000120146",
            "02046000000000003720"
        ];
        var documents = new StubGisMtDocumentRepository();
        var marks = new StubGisMtMarkRepository();
        var sut = CreateSut(client, documents, marks, new StubGisMtRequestRepository());

        var result = await sut.Sync(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.Error);
        Assert.Equal([1], client.CisesInfoBatches);
        var saved = Assert.Single(marks.SaveRangeCalls);
        var mark = Assert.Single(saved);
        Assert.Equal(cis, mark.Cis);
        var document = Assert.Single(documents.Saved, item => item.Number == "B");
        Assert.Equal(1, document.MarksCount);
    }

    private static StubGisMtTrueApiClient Document(string number) => new()
    {
        DocumentListJson = $$"""
        {"results":[
          {"number":"{{number}}","input":true,"type":"UNIVERSAL_TRANSFER_DOCUMENT","status":"CHECKED_OK","senderInn":"111","receiverInn":"1234567890","productGroup":"milk","docDate":"2026-11-17T10:00:00Z"}
        ],"nextPage":false}
        """
    };

    /// <summary>
    /// Проход сообщает шаг по каждой группе: вкладка «Фоновые задачи» показывает,
    /// сколько уже загружено, пока проход идёт.
    /// </summary>
    [Fact]
    public async Task Загрузка_документов_сообщает_шаг_по_группе()
    {
        var sut = CreateSut(
            new StubGisMtTrueApiClient(),
            new StubGisMtDocumentRepository(),
            new StubGisMtMarkRepository(),
            new StubGisMtRequestRepository());
        var steps = new List<string>();

        var result = await sut.Sync(Organization(), UtcNow, steps.Add);

        Assert.True(result.IsSuccess);
        Assert.Contains("группа milk: документов 0, марок 0", steps);
    }

    private static GisMtDocumentsSyncService CreateSut(
        StubGisMtTrueApiClient client,
        StubGisMtDocumentRepository documents,
        StubGisMtMarkRepository marks,
        StubGisMtRequestRepository requests)
    {
        var state = new StubApplicationState();
        state.Tokens["1234567890"] = "token";

        return new GisMtDocumentsSyncService(
            client,
            documents,
            marks,
            requests,
            state,
            NullLogger<GisMtDocumentsSyncService>.Instance);
    }

    private static OrganizationEntity Organization() => new()
    {
        Id = "o1",
        Name = "Орг",
        Inn = "1234567890",
        GisMtProductGroups = [new GisMtConnectedProductGroup { Code = 8, Name = "milk", GroupName = "Молочная продукция" }]
    };
}
