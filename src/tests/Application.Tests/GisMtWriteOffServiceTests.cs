using System.Text.Json;
using Application.GisMt.Services;
using CSharpFunctionalExtensions;
using Domain.Configuration;
using Domain.Configuration.Interfaces;
using Domain.Entitys.Organization;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Domain.TrueApiIntegration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public class GisMtWriteOffServiceTests
{
    private static readonly DateTime UtcNow = new(2026, 11, 18, 5, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Без включённого автосписания ни акт, ни марки не трогаются.
    /// </summary>
    [Fact]
    public async Task Без_автосписания_акт_не_создаётся()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: false);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Empty(receipts.Saved);
        Assert.Empty(marks.StateChanges);
    }

    /// <summary>
    /// Автосписание без отправки создаёт черновик и не меняет пометку «списана».
    /// </summary>
    [Fact]
    public async Task Без_отправки_остаётся_черновик()
    {
        var (sut, marks, receipts, signer) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Draft, receipt.Status);
        Assert.Empty(signer.Bodies);
        Assert.Empty(marks.StateChanges);
    }

    /// <summary>
    /// Отправка подписывает акт и помечает марки проданными.
    /// </summary>
    [Fact]
    public async Task Отправка_помечает_марки_и_заполняет_номер_документа()
    {
        var (sut, marks, receipts, signer) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var mark = Mark("c1", "s1");
        marks.ExpiredMarks.Add(mark);
        await marks.Save(mark);

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
        Assert.Equal("doc-1", receipt.GisMtDocumentId);
        Assert.True(marks.Store["s1"].Sold);
        Assert.Contains("\"action\":\"EXPIRATION\"", Assert.Single(signer.Bodies));
    }

    /// <summary>
    /// Отказ Честного знака не ставит пометку и оставляет акт с ошибкой.
    /// </summary>
    [Fact]
    public async Task Ошибка_отправки_не_ставит_пометку()
    {
        var (sut, marks, receipts, _) = CreateSut(Result.Failure<string>("Честный знак отказал"));
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var mark = Mark("c1", "s1");
        marks.ExpiredMarks.Add(mark);
        await marks.Save(mark);

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Error, receipt.Status);
        Assert.Contains("отказал", receipt.Error);
        Assert.False(marks.Store["s1"].Sold);
        Assert.Empty(marks.StateChanges);
        Assert.NotEmpty(result.Value.Error);
    }

    /// <summary>
    /// Пометка «списана» ставится только после того, как акт сохранён отправленным с номером документа.
    /// </summary>
    [Fact]
    public async Task Пометка_ставится_после_сохранения_отправленного_акта()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var mark = Mark("c1", "s1");
        marks.ExpiredMarks.Add(mark);
        await marks.Save(mark);

        marks.OnStateChange = (_, sold) =>
        {
            if (!sold)
                return;

            var saved = Assert.Single(receipts.Saved);
            Assert.Equal(GisMtReceiptStatus.Sent, saved.Status);
            Assert.Equal("doc-1", saved.GisMtDocumentId);
        };

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal([("s1", true)], marks.StateChanges);
        Assert.True(marks.Store["s1"].Sold);
    }

    /// <summary>
    /// Остановка процесса во время отправки оставляет акт ошибкой, а марку — без пометки.
    /// </summary>
    [Fact]
    public async Task Отмена_отправки_оставляет_ошибку_без_пометки()
    {
        var client = new StubGisMtTrueApiClient();
        using var cts = new CancellationTokenSource();
        client.OnCreateReceipt = () =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        };
        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var mark = Mark("c1", "s1");
        marks.ExpiredMarks.Add(mark);
        await marks.Save(mark);

        var thrown = await Record.ExceptionAsync(() => sut.Run(organization, UtcNow, cancellationToken: cts.Token));

        Assert.IsType<OperationCanceledException>(thrown);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Error, receipt.Status);
        Assert.Contains("остановкой процесса", receipt.Error);
        Assert.Empty(marks.StateChanges);
        Assert.False(marks.Store["s1"].Sold);
    }

    /// <summary>
    /// Отправленный акт не откатывается, но и код без пометки не должен уйти вторым актом:
    /// акт остаётся отправляемым, пока пометка не встанет.
    /// </summary>
    [Fact]
    public async Task Ошибка_пометки_после_отправки_оставляет_акт_отправляемым()
    {
        var client = new StubGisMtTrueApiClient();
        var rejected = new StubGisMtMarkRepository { RejectSoldSgtin = "s2" };
        var (sut, marks, receipts, _) = CreateSut(client: client, marks: rejected);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        await marks.Save(Mark("c1", "s1"));
        await marks.Save(Mark("c2", "s2"));
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        marks.ExpiredMarks.Add(Mark("c2", "s2"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Single(client.CreateReceiptCalls);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Sending, receipt.Status);
        Assert.Equal("doc-1", receipt.GisMtDocumentId);
        Assert.False(marks.Store["s2"].Sold);
        Assert.Contains("не обновлена", result.Value.Error);
    }

    /// <summary>
    /// Истечение времени True API — обычный отказ: акт с ошибкой, пометки нет, текст про таймаут.
    /// </summary>
    [Fact]
    public async Task Таймаут_True_api_не_выглядит_остановкой_процесса()
    {
        var client = new StubGisMtTrueApiClient
        {
            CreateReceiptResult = Result.Failure<string>("True API не ответил за отведённое время")
        };
        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var mark = Mark("c1", "s1");
        marks.ExpiredMarks.Add(mark);
        await marks.Save(mark);

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Error, receipt.Status);
        Assert.Contains("не ответил", receipt.Error);
        Assert.DoesNotContain("остановкой", receipt.Error);
        Assert.False(marks.Store["s1"].Sold);
    }

    /// <summary>
    /// Чужое прерывание (не токен вызова) не пишется на акт текстом остановки процесса:
    /// акт остаётся отправляемым, исключение идёт наружу.
    /// </summary>
    [Fact]
    public async Task Чужое_прерывание_не_пишется_остановкой_процесса()
    {
        var client = new StubGisMtTrueApiClient
        {
            OnCreateReceipt = () => throw new OperationCanceledException()
        };
        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var mark = Mark("c1", "s1");
        marks.ExpiredMarks.Add(mark);
        await marks.Save(mark);

        var thrown = await Record.ExceptionAsync(() => sut.Run(organization, UtcNow));

        Assert.IsType<OperationCanceledException>(thrown);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Sending, receipt.Status);
        Assert.DoesNotContain("остановкой", receipt.Error);
    }

    /// <summary>
    /// Прерванная отправка с уже полученным номером документа дописывается локально: акт отправлен,
    /// марка помечена, повторного POST нет.
    /// </summary>
    [Fact]
    public async Task Прерванная_отправка_дописывается_без_повторного_запроса()
    {
        var client = new StubGisMtTrueApiClient();
        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        await marks.Save(Mark("c1", "s1"));
        receipts.Saved.Add(Receipt(organization, GisMtReceiptStatus.Sending, "doc-7"));

        var result = await sut.Recover(organization);

        Assert.True(result.IsSuccess);
        Assert.Empty(client.CreateReceiptCalls);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
        Assert.Equal("doc-7", receipt.GisMtDocumentId);
        Assert.True(marks.Store["s1"].Sold);
    }

    /// <summary>
    /// Прерванная отправка без номера документа становится ошибкой: пометки нет, код снова свободен.
    /// </summary>
    [Fact]
    public async Task Прерванная_отправка_без_номера_документа_становится_ошибкой()
    {
        var client = new StubGisMtTrueApiClient();
        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        await marks.Save(Mark("c1", "s1"));
        receipts.Saved.Add(Receipt(organization, GisMtReceiptStatus.Sending));

        var result = await sut.Recover(organization);

        Assert.True(result.IsSuccess);
        Assert.Empty(client.CreateReceiptCalls);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Error, receipt.Status);
        Assert.Contains("остановкой процесса", receipt.Error);
        Assert.False(marks.Store["s1"].Sold);
        Assert.Empty(marks.StateChanges);
    }

    /// <summary>
    /// Ошибка чтения резерва не должна выглядеть как пустой список: акты в этом проходе не создаются.
    /// </summary>
    [Fact]
    public async Task Ошибка_чтения_резерва_не_создаёт_акт()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        receipts.SendingError = "CouchDB недоступна";

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal("CouchDB недоступна", result.Value.Error);
        Assert.Empty(receipts.Saved);
    }

    /// <summary>
    /// Все коды из резерва, длиннее прежней страницы CouchDB, остаются вне нового акта.
    /// </summary>
    [Fact]
    public async Task Тридцать_занятых_кодов_не_попадают_в_акт()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        var reserved = Enumerable.Range(0, 30).Select(i => $"c{i}").ToList();
        receipts.Saved.Add(new GisMtReceiptEntity
        {
            Id = "sending",
            OrganisationInn = organization.Inn,
            ProductGroup = "milk",
            Status = GisMtReceiptStatus.Sending,
            Lines = reserved.Select(cis => new GisMtReceiptLine { Cis = cis, SGtin = "s-" + cis }).ToList()
        });

        foreach (var cis in reserved)
            marks.ExpiredMarks.Add(Mark(cis, "s-" + cis));

        marks.ExpiredMarks.Add(Mark("free", "s-free"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved, item => item.Status == GisMtReceiptStatus.Draft);
        var line = Assert.Single(receipt.Lines);
        Assert.Equal("free", line.Cis);
    }

    /// <summary>
    /// Пачка размера акта читается, пока не придёт короткая: в акты попадают все просроченные.
    /// </summary>
    [Fact]
    public async Task Просроченные_дочитываются_пачками()
    {
        var parameters = new FixedParameters();
        parameters.Value.ServerSettings.GisMtReceiptLines = 2;
        var (sut, marks, receipts, _) = CreateSut(parameters: parameters);
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);

        for (var i = 0; i < 5; i++)
            marks.ExpiredMarks.Add(Mark($"c{i}", $"s{i}"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, marks.ExpiredUnsoldCalls);
        Assert.Equal(5, receipts.Saved.Sum(receipt => receipt.Lines.Count));
        Assert.Equal(
            ["s0", "s1", "s2", "s3", "s4"],
            receipts.Saved.SelectMany(receipt => receipt.Lines).Select(line => line.SGtin).OrderBy(id => id));
    }

    /// <summary>
    /// Вчерашний черновик уходит в этом проходе, даже если новых просроченных нет.
    /// </summary>
    [Fact]
    public async Task Старый_черновик_отправляется_в_том_же_проходе()
    {
        var client = new StubGisMtTrueApiClient();
        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var draft = new GisMtReceiptEntity
        {
            Id = "old",
            OrganisationInn = organization.Inn,
            ProductGroup = "milk",
            ProductGroupId = 8,
            Status = GisMtReceiptStatus.Draft,
            CreatedAt = UtcNow.AddDays(-1),
            Lines = [new GisMtReceiptLine { Cis = "c-old", SGtin = "s-old", Gtin = "04610000000001" }]
        };
        receipts.Saved.Add(draft);
        var expired = Mark("c-old", "s-old");
        marks.ExpiredMarks.Add(expired);
        await marks.Save(expired);

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Single(client.CreateReceiptCalls);
        Assert.Equal(GisMtReceiptStatus.Sent, receipts.Saved.Single(item => item.Id == "old").Status);
    }

    /// <summary>
    /// Ручная отправка черновика идёт тем же путём, что и фоновая: подпись, документ и пометка «списана».
    /// </summary>
    [Fact]
    public async Task Ручная_отправка_черновика_помечает_марки()
    {
        var client = new StubGisMtTrueApiClient();
        var (sut, marks, receipts, signer) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        var receipt = Receipt(organization, GisMtReceiptStatus.Draft);
        receipts.Saved.Add(receipt);
        await marks.Save(Mark("c1", "s1"));

        var result = await sut.SendDraft(organization, receipt, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Single(client.CreateReceiptCalls);
        Assert.Contains("\"action\":\"EXPIRATION\"", Assert.Single(signer.Bodies));
        Assert.Equal(GisMtReceiptStatus.Sent, receipts.Saved.Single(item => item.Id == "r1").Status);
        Assert.Equal("doc-1", receipt.GisMtDocumentId);
        Assert.True(marks.Store["s1"].Sold);
    }

    /// <summary>
    /// Отправленный акт второй раз в Честный знак не уходит: повторная кнопка не создаёт второй документ.
    /// </summary>
    [Fact]
    public async Task Отправленный_акт_вручную_не_уходит_второй_раз()
    {
        var client = new StubGisMtTrueApiClient();
        var (sut, _, receipts, signer) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var receipt = Receipt(organization, GisMtReceiptStatus.Sent, "doc-1");
        receipts.Saved.Add(receipt);

        var result = await sut.SendDraft(organization, receipt, UtcNow);

        Assert.True(result.IsFailure);
        Assert.Empty(client.CreateReceiptCalls);
        Assert.Empty(signer.Bodies);
        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
    }

    /// <summary>
    /// Отказ Честного знака при ручной отправке остаётся в акте, пометка «списана» не ставится.
    /// </summary>
    [Fact]
    public async Task Отказ_при_ручной_отправке_оставляет_ошибку_в_акте()
    {
        var (sut, marks, receipts, _) = CreateSut(createReceipt: Result.Failure<string>("Честный знак отказал"));
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        var receipt = Receipt(organization, GisMtReceiptStatus.Draft);
        receipts.Saved.Add(receipt);
        await marks.Save(Mark("c1", "s1"));

        var result = await sut.SendDraft(organization, receipt, UtcNow);

        Assert.True(result.IsFailure);
        Assert.Contains("отказал", result.Error);
        Assert.Equal(GisMtReceiptStatus.Error, receipt.Status);
        Assert.False(marks.Store["s1"].Sold);
    }

    /// <summary>
    /// Возврат в черновик — единственный путь повторной отправки: акт с ошибкой снова черновик.
    /// </summary>
    [Fact]
    public async Task Возврат_в_черновик_разрешает_отправку()
    {
        var (sut, _, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        var receipt = Receipt(organization, GisMtReceiptStatus.Error);
        receipt.Error = "Отправка прервана остановкой процесса";
        receipts.Saved.Add(receipt);

        var returned = await sut.ReturnToDraft(receipt);

        Assert.True(returned.IsSuccess);
        Assert.Equal(GisMtReceiptStatus.Draft, receipt.Status);
        Assert.Equal(string.Empty, receipt.Error);
        Assert.Equal(GisMtReceiptStatus.Draft, receipts.Saved.Single(item => item.Id == "r1").Status);
        Assert.True(GisMtReceiptRules.CanSend(receipt));
    }

    /// <summary>
    /// Отправленный акт в черновик не возвращается: второй отправки не будет.
    /// </summary>
    [Fact]
    public async Task Отправленный_акт_в_черновик_не_возвращается()
    {
        var (sut, _, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var receipt = Receipt(organization, GisMtReceiptStatus.Sent, "doc-1");
        receipts.Saved.Add(receipt);

        var returned = await sut.ReturnToDraft(receipt);

        Assert.True(returned.IsFailure);
        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
        Assert.Equal("doc-1", receipts.Saved.Single(item => item.Id == "r1").GisMtDocumentId);
    }

    /// <summary>
    /// Отправка Честным знаком принята, а пометка не легла: акт остаётся отправляемым,
    /// но с текстом ошибки, иначе карточка молчит о причине.
    /// </summary>
    [Fact]
    public async Task Дописывание_акта_помечает_марку_по_КИ_без_sGTIN()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var receipt = Receipt(organization, GisMtReceiptStatus.Sending, "doc-1");
        receipt.Lines = [new GisMtReceiptLine { Cis = "c1", SGtin = "", Gtin = "046" }];
        receipts.Saved.Add(receipt);
        var mark = Mark("c1", "");
        mark.Id = "c1";
        await marks.Save(mark);

        var finished = await sut.Finish(receipt);

        Assert.True(finished.IsSuccess);
        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
        Assert.True(marks.Store["c1"].Sold);
    }

    /// <summary>
    /// Пометка не легла — акт остаётся отправляемым, а причина видна в поле ошибки.
    /// </summary>
    [Fact]
    public async Task Отказ_пометки_пишется_в_ошибку_акта()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var receipt = Receipt(organization, GisMtReceiptStatus.Sending, "doc-1");
        receipt.Lines = [new GisMtReceiptLine { Cis = "c1", SGtin = "", Gtin = "046" }];
        receipts.Saved.Add(receipt);
        var mark = Mark("c1", "");
        mark.Id = "c1";
        await marks.Save(mark);
        marks.RejectSoldSgtin = "c1";

        var finished = await sut.Finish(receipt);

        Assert.True(finished.IsFailure);
        Assert.Equal(GisMtReceiptStatus.Sending, receipt.Status);
        Assert.Contains("не обновлена", receipt.Error);
        Assert.False(marks.Store["c1"].Sold);
    }

    /// <summary>
    /// Черновик не дописывают: документ в Честном знаке ещё не создан.
    /// </summary>
    [Fact]
    public async Task Черновик_не_дописывается()
    {
        var (sut, _, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        var receipt = Receipt(organization, GisMtReceiptStatus.Draft);
        receipts.Saved.Add(receipt);

        var finished = await sut.Finish(receipt);

        Assert.True(finished.IsFailure);
        Assert.Equal(GisMtReceiptStatus.Draft, receipt.Status);
    }

    /// <summary>
    /// Без токена тип упаковки не прочитать: акт не собирается, марка не помечается списанной.
    /// </summary>
    [Fact]
    public async Task Без_токена_акт_не_собирается()
    {
        var (sut, marks, receipts, _) = CreateSut(withToken: false);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        await marks.Save(Mark("c1", "s1"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsFailure);
        Assert.Contains("токен", result.Error);
        Assert.Empty(receipts.Saved);
        Assert.Empty(marks.StateChanges);
    }

    /// <summary>
    /// Ошибка чтения марок не выглядит как пустой список и не создаёт акты.
    /// </summary>
    [Fact]
    public async Task Ошибка_чтения_марок_останавливает_проход()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        marks.ExpiredUnsoldError = "Не удалось отобрать марки для списания";

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsFailure);
        Assert.Equal("Не удалось отобрать марки для списания", result.Error);
        Assert.Empty(receipts.Saved);
    }

    /// <summary>
    /// Отказ подписи не уходит в Честный знак и остаётся в журнале с телом акта.
    /// </summary>
    [Fact]
    public async Task Отказ_подписи_пишется_в_журнал()
    {
        var requests = new StubGisMtRequestRepository();
        var client = new StubGisMtTrueApiClient();
        var signer = new StubGisMtReceiptSigner { SignResult = Result.Failure<string>("сертификат не найден") };
        var (sut, marks, _, _) = CreateSut(client: client, signer: signer, requests: requests);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        await marks.Save(Mark("c1", "s1"));

        await sut.Run(organization, UtcNow);

        Assert.Empty(client.CreateReceiptCalls);
        var entry = Assert.Single(requests.Records, record => record.Method == "lk/documents/create");
        Assert.Equal("lk/documents/create", entry.Method);
        Assert.Contains("\"action\":\"EXPIRATION\"", entry.RequestBody);
        Assert.Contains("\"cis\":\"c1\"", entry.RequestBody);
        Assert.Equal(string.Empty, entry.ResponseBody);
        Assert.Contains("сертификат", entry.Error);
    }

    /// <summary>
    /// Отказ Честного знака: в журнал идёт короткий текст (путь и код), тело ответа — отдельным полем.
    /// В акт и отчёт тот же короткий текст, без тела.
    /// </summary>
    [Fact]
    public async Task Отказ_Честного_знака_кладёт_тело_в_журнал()
    {
        var requests = new StubGisMtRequestRepository();
        var client = new StubGisMtTrueApiClient
        {
            CreateReceiptResult = Result.Failure<string>(
                "https://markirovka.crpt.ru/api/v3/true-api/lk/documents/create?pg=milk вернул 500: {\"error\":\"x\"}")
        };
        var (sut, marks, receipts, _) = CreateSut(client: client, requests: requests);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        await marks.Save(Mark("c1", "s1"));

        var result = await sut.Run(organization, UtcNow);

        var entry = Assert.Single(requests.Records, record => record.Method == "lk/documents/create");
        Assert.Equal("/api/v3/true-api/lk/documents/create вернул 500", entry.Error);
        Assert.Equal("{\"error\":\"x\"}", entry.ResponseBody);
        Assert.Contains("\"action\":\"EXPIRATION\"", entry.RequestBody);

        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal("/api/v3/true-api/lk/documents/create вернул 500", receipt.Error);
        Assert.DoesNotContain("error", result.Value.Error);
    }

    [Fact]
    public async Task Ошибка_сохранения_sent_не_закрывает_проход()
    {
        var (sut, marks, receipts, _) = CreateSut();
        receipts.RejectStatus = GisMtReceiptStatus.Sent;
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        await marks.Save(Mark("c1", "s1"));

        var result = await sut.Run(organization, UtcNow);

        var error = result.IsFailure ? result.Error : result.Value.Error;
        Assert.False(GisMtSchedule.Stamp(error));
        Assert.Contains("сохран", error);
        Assert.DoesNotContain(receipts.Saved, receipt => receipt.Status == GisMtReceiptStatus.Sent);
    }

    [Fact]
    public async Task Ошибка_сохранения_error_не_закрывает_проход()
    {
        var (sut, marks, receipts, _) = CreateSut(Result.Failure<string>("Честный знак отказал"));
        receipts.RejectStatus = GisMtReceiptStatus.Error;
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        await marks.Save(Mark("c1", "s1"));

        var result = await sut.Run(organization, UtcNow);

        var error = result.IsFailure ? result.Error : result.Value.Error;
        Assert.False(GisMtSchedule.Stamp(error));
        Assert.Contains("сохран", error);
    }

    /// <summary>
    /// Код отправляемого акта в новый черновик не берётся: второй документ Честный знак отклонит.
    /// Код уже лежащего черновика в пересборку входит.
    /// </summary>
    [Fact]
    public async Task Отправляемый_код_не_попадает_в_черновик_а_код_черновика_остаётся()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        marks.ExpiredMarks.Add(Mark("c2", "s2"));
        marks.ExpiredMarks.Add(Mark("c3", "s3"));
        receipts.Saved.Add(new GisMtReceiptEntity
        {
            Id = "sending",
            OrganisationInn = organization.Inn,
            ProductGroup = "milk",
            Status = GisMtReceiptStatus.Sending,
            Lines = [new GisMtReceiptLine { Cis = "c1", SGtin = "s1" }]
        });
        receipts.Saved.Add(new GisMtReceiptEntity
        {
            Id = "old",
            OrganisationInn = organization.Inn,
            ProductGroup = "milk",
            Status = GisMtReceiptStatus.Draft,
            Lines = [new GisMtReceiptLine { Cis = "c2", SGtin = "s2" }]
        });

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var draft = Assert.Single(receipts.Saved, item => item.Id == "old");
        Assert.Equal(GisMtReceiptStatus.Draft, draft.Status);
        Assert.Equal(["c2", "c3"], draft.Lines.Select(line => line.Cis).OrderBy(cis => cis).ToArray());
        Assert.DoesNotContain(receipts.Saved, item => item.Id != "old" && item.Id != "sending");
    }

    /// <summary>
    /// Второй черновик той же группы не уходит следом за пересобранным: иначе один код отправится дважды.
    /// </summary>
    [Fact]
    public async Task Лишний_черновик_группы_не_отправляется()
    {
        var client = new StubGisMtTrueApiClient();
        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var mark = Mark("c1", "s1");
        marks.ExpiredMarks.Add(mark);
        await marks.Save(mark);
        receipts.Saved.Add(new GisMtReceiptEntity
        {
            Id = "keep",
            OrganisationInn = organization.Inn,
            ProductGroup = "milk",
            Status = GisMtReceiptStatus.Draft,
            Lines = [new GisMtReceiptLine { Cis = "c-old", SGtin = "s-old" }]
        });
        receipts.Saved.Add(new GisMtReceiptEntity
        {
            Id = "extra",
            OrganisationInn = organization.Inn,
            ProductGroup = "milk",
            Status = GisMtReceiptStatus.Draft,
            Lines = [new GisMtReceiptLine { Cis = "c-old", SGtin = "s-old" }]
        });

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Single(client.CreateReceiptCalls);
        Assert.Equal(GisMtReceiptStatus.Sent, receipts.Saved.Single(item => item.Id == "keep").Status);
        Assert.Equal(GisMtReceiptStatus.Error, receipts.Saved.Single(item => item.Id == "extra").Status);
    }

    /// <summary>
    /// Отмена до сохранения акта не закрывает день: пустая ошибка для воркера — успех.
    /// </summary>
    [Fact]
    public async Task Отмена_списания_до_акта_не_пустой_успех()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var thrown = await Record.ExceptionAsync(() => sut.Run(organization, UtcNow, cancellationToken: cts.Token));

        Assert.IsType<OperationCanceledException>(thrown);
        Assert.Empty(receipts.Saved);
    }

    /// <summary>
    /// Отмена перед отправкой черновиков не закрывает день.
    /// </summary>
    [Fact]
    public async Task Отмена_отправки_актов_не_пустой_успех()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        using var cts = new CancellationTokenSource();
        receipts.OnDrafts = () => cts.Cancel();

        var thrown = await Record.ExceptionAsync(() => sut.Run(organization, UtcNow, cancellationToken: cts.Token));

        Assert.IsType<OperationCanceledException>(thrown);
        Assert.DoesNotContain(receipts.Saved, receipt => receipt.Status != GisMtReceiptStatus.Draft);
    }

    /// <summary>
    /// Упаковка, вложения которой тоже в подборе, в акт не попадает: Честный знак раскрывает упаковку
    /// и считает вложение повтором, из-за чего документ отклоняется.
    /// </summary>
    [Fact]
    public async Task Упаковка_с_выбранным_вложением_не_попадает_в_акт()
    {
        var client = new StubGisMtTrueApiClient();
        client.PackageTypesByCode["p1"] = "GROUP";
        client.Aggregation["p1"] = ["c1"];

        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        marks.ExpiredMarks.Add(Mark("p1", "s2"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        var line = Assert.Single(receipt.Lines);
        Assert.Equal("c1", line.Cis);
        Assert.Equal([1], client.AggregatedListBatches);
    }

    /// <summary>
    /// Упаковка без вложений в подборе остаётся: она выбывает целиком, и повтора в документе не будет.
    /// </summary>
    [Fact]
    public async Task Упаковка_без_выбранных_вложений_остаётся_в_акте()
    {
        var client = new StubGisMtTrueApiClient();
        client.PackageTypesByCode["p1"] = "GROUP";
        client.Aggregation["p1"] = ["c9"];

        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        marks.ExpiredMarks.Add(Mark("p1", "s2"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(["c1", "p1"], receipt.Lines.Select(line => line.Cis).OrderBy(cis => cis));
    }

    /// <summary>
    /// Вложения упаковок недоступны не для всех товарных групп: тогда в акт идут только штучные марки,
    /// а списание не срывается. Упаковки расформируются, когда выбудут их вложения.
    /// </summary>
    [Fact]
    public async Task Отказ_агрегации_оставляет_в_акте_только_штучные_марки()
    {
        var client = new StubGisMtTrueApiClient
        {
            AggregationError = "cises/aggregated/list вернул 404"
        };
        client.PackageTypesByCode["p1"] = "GROUP";

        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        marks.ExpiredMarks.Add(Mark("p1", "s2"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.Error);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(["c1"], receipt.Lines.Select(line => line.Cis));
    }

    /// <summary>
    /// Нечитаемый cises/info не останавливает списание: группа собирается без проверки упаковок,
    /// как и в fmu-api, иначе один запрос оставлял бы без актов всю организацию.
    /// </summary>
    [Fact]
    public async Task Отказ_cises_info_не_останавливает_списание()
    {
        var client = new StubGisMtTrueApiClient { CisesInfoBody = "not-json" };

        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        marks.ExpiredMarks.Add(Mark("p1", "s2"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(string.Empty, result.Value.Error);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(["c1", "p1"], receipt.Lines.Select(line => line.Cis).OrderBy(cis => cis));
    }

    /// <summary>
    /// Две строки остатков с одним КИ дают в документе один код: Честный знак отклоняет повторы,
    /// а пометка «списана» ложится на обе строки.
    /// </summary>
    [Fact]
    public async Task Дубли_кодов_уходят_в_документ_один_раз()
    {
        var (sut, marks, receipts, signer) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var first = Mark("c1", "s1");
        var second = Mark("c1", "s2");
        marks.ExpiredMarks.Add(first);
        marks.ExpiredMarks.Add(second);
        await marks.Save(first);
        await marks.Save(second);

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Single(receipts.Saved);

        using var body = JsonDocument.Parse(Assert.Single(signer.Bodies));
        var products = body.RootElement.GetProperty("products")
            .EnumerateArray()
            .Select(product => product.GetProperty("cis").GetString())
            .ToList();

        Assert.Equal(["c1"], products);
        Assert.Equal([("s1", true), ("s2", true)], marks.StateChanges);
    }

    /// <summary>
    /// Чтение типов упаковок и вложений попадает в журнал: по нему разбирают отказ Честного знака.
    /// </summary>
    [Fact]
    public async Task Чтение_упаковок_пишется_в_журнал()
    {
        var requests = new StubGisMtRequestRepository();
        var client = new StubGisMtTrueApiClient();
        client.PackageTypesByCode["p1"] = "GROUP";
        client.Aggregation["p1"] = ["c1"];

        var (sut, marks, _, _) = CreateSut(client: client, requests: requests);
        var organization = Organization(autoWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        marks.ExpiredMarks.Add(Mark("p1", "s2"));

        await sut.Run(organization, UtcNow);

        Assert.Contains(requests.Records, record => record.Method == "cises/info" && record.Completed);
        Assert.Contains(requests.Records, record => record.Method == "cises/aggregated/list" && record.Completed);
    }

    /// <summary>
    /// Старый черновик с упаковкой отправляется без неё: её вложения уже в акте, и Честный знак
    /// отклонил бы документ с повтором. Такой акт до проверки упаковок успевал накопиться.
    /// </summary>
    [Fact]
    public async Task Старый_черновик_с_упаковкой_отправляется_без_неё()
    {
        var client = new StubGisMtTrueApiClient();
        client.PackageTypesByCode["p1"] = "LEVEL1";
        client.Aggregation["p1"] = ["c1"];

        var (sut, marks, receipts, signer) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        await receipts.Save(DraftWith(organization, "c1", "p1"));
        await marks.Save(Mark("c1", "c1"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
        Assert.Equal(["c1"], receipt.Lines.Select(line => line.Cis));

        using var body = JsonDocument.Parse(Assert.Single(signer.Bodies));
        var products = body.RootElement.GetProperty("products")
            .EnumerateArray()
            .Select(product => product.GetProperty("cis").GetString())
            .ToList();

        Assert.Equal(["c1"], products);
    }

    /// <summary>
    /// Недоступные типы упаковок не срывают отправку: акт уходит как есть, иначе черновик
    /// не отправить никогда, пока Честный знак не ответит.
    /// </summary>
    [Fact]
    public async Task Недоступные_типы_упаковок_не_срывают_отправку()
    {
        var client = new StubGisMtTrueApiClient { CisesInfoBody = "not-json" };

        var (sut, marks, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        await receipts.Save(DraftWith(organization, "c1", "p1"));
        await marks.Save(Mark("c1", "c1"));
        await marks.Save(Mark("p1", "p1"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
        Assert.Equal(["c1", "p1"], receipt.Lines.Select(line => line.Cis).OrderBy(cis => cis));
    }

    /// <summary>
    /// Неотправленный черновик перед проходом сверяется с оборотом: код, который Честный знак уже
    /// вывел, из акта убирается, а дата обработки становится сегодняшней.
    /// </summary>
    [Fact]
    public async Task Черновик_теряет_код_выбывший_в_ГИС_МТ()
    {
        var client = new StubGisMtTrueApiClient();
        client.CisStatusByCode["c2"] = "WITHDRAWN";

        var (sut, _, receipts, _) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: false);
        await receipts.Save(DraftWith(organization, "c1", "c2"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Draft, receipt.Status);
        Assert.Equal(["c1"], receipt.Lines.Select(line => line.Cis));
        Assert.Equal(UtcNow, receipt.UpdatedAt);
    }

    /// <summary>
    /// Если все коды черновика выбыли, отправлять нечего: акт получает ошибку, а не пустой документ,
    /// который Честный знак отклонит. Строки акта остаются: по ним видно, что списывали.
    /// </summary>
    [Fact]
    public async Task Черновик_без_кодов_в_обороте_становится_ошибкой()
    {
        var client = new StubGisMtTrueApiClient();
        client.CisStatusByCode["c1"] = "WITHDRAWN";
        client.CisStatusByCode["c2"] = "RETIRED";

        var (sut, _, receipts, signer) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        await receipts.Save(DraftWith(organization, "c1", "c2"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Error, receipt.Status);
        Assert.Contains("выбыли", receipt.Error);
        Assert.Equal(2, receipt.Lines.Count);
        Assert.Empty(signer.Bodies);
    }

    /// <summary>
    /// Локальные остатки могли пометить код списанным, хотя Честный знак его не вывел. Акт всё равно
    /// уходит: иначе черновик пустел с текстом «все марки акта выбыли из оборота», хотя код в обороте.
    /// </summary>
    [Fact]
    public async Task Черновик_с_списанными_в_остатках_кодами_отправляется()
    {
        var client = new StubGisMtTrueApiClient();
        var (sut, marks, receipts, signer) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        await receipts.Save(DraftWith(organization, "c1", "c2"));

        var first = Mark("c1", "c1");
        first.Sold = true;
        await marks.Save(first);
        var second = Mark("c2", "c2");
        second.Sold = true;
        await marks.Save(second);

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
        Assert.Equal(["c1", "c2"], receipt.Lines.Select(line => line.Cis));
        Assert.Contains("\"cis\":\"c1\"", Assert.Single(signer.Bodies));
    }

    /// <summary>
    /// Один код с недопустимым статусом не должен отправлять в отказ весь акт: Честный знак отклоняет
    /// документ целиком, поэтому такая строка убирается перед отправкой, а остальные коды уходят.
    /// </summary>
    [Fact]
    public async Task Код_с_недопустимым_статусом_не_попадает_в_документ()
    {
        var client = new StubGisMtTrueApiClient();
        client.CisStatusByCode["c2"] = "APPLIED";

        var (sut, marks, receipts, signer) = CreateSut(client: client);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        await receipts.Save(DraftWith(organization, "c1", "c2"));
        await marks.Save(Mark("c1", "c1"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
        Assert.Equal(["c1"], receipt.Lines.Select(line => line.Cis));

        using var body = JsonDocument.Parse(Assert.Single(signer.Bodies));
        var products = body.RootElement.GetProperty("products")
            .EnumerateArray()
            .Select(product => product.GetProperty("cis").GetString())
            .ToList();

        Assert.Equal(["c1"], products);
    }

    /// <summary>
    /// По логу видно, когда проход начался и чем закончился: сколько просроченных нашёл,
    /// сколько марок добавил в акты и какой документ создал Честный знак.
    /// </summary>
    [Fact]
    public async Task Списание_пишет_в_лог_старт_итог_и_созданный_документ()
    {
        var log = new LineLog<GisMtWriteOffService>();
        var (sut, marks, receipts, _) = CreateSut(log: log);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var mark = Mark("c1", "s1");
        marks.ExpiredMarks.Add(mark);
        await marks.Save(mark);

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);

        Assert.Contains(log.Lines, line => line.Contains("списание") && line.Contains("начато"));
        Assert.Contains(
            log.Lines,
            line => line.Contains($"акт {receipt.Id}") && line.Contains("отправлен") && line.Contains("doc-1"));
        Assert.Contains(
            log.Lines,
            line => line.Contains("завершено")
                && line.Contains("просрочено 1")
                && line.Contains("актов 1")
                && line.Contains("в черновиках 1")
                && line.Contains("отправлено актов 1"));
    }

    /// <summary>
    /// Пока проход идёт, он сообщает шаги: по ним вкладка «Фоновые задачи» показывает,
    /// сколько уже сделано, а не только «выполняется».
    /// </summary>
    [Fact]
    public async Task Списание_сообщает_шаги_пока_работает()
    {
        var (sut, marks, receipts, _) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        await marks.Save(Mark("c1", "s1"));
        var steps = new List<string>();

        var result = await sut.Run(organization, UtcNow, steps.Add);

        Assert.True(result.IsSuccess);
        Assert.Single(receipts.Saved);
        Assert.Contains(steps, step => step == "просроченных марок 1");
        Assert.Contains(steps, step => step == "актов 1, марок в черновиках 1");
        Assert.Contains(steps, step => step == "отправлено актов 1 из 1");
    }

    /// <summary>
    /// Выключенное автосписание не пишет в лог пустой проход и объясняет итог в отчёте:
    /// иначе строка задачи молчала бы о причине.
    /// </summary>
    [Fact]
    public async Task Выключенное_автосписание_объясняет_итог_и_молчит_в_логе()
    {
        var log = new LineLog<GisMtWriteOffService>();
        var (sut, _, _, _) = CreateSut(log: log);
        var organization = Organization(autoWriteOff: false);

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal("автосписание выключено", result.Value.Note);
        Assert.Empty(log.Lines);
    }

    /// <summary>
    /// Отказ отправки не отменяет окончание прохода: в логе остаются счётчики и причина.
    /// </summary>
    [Fact]
    public async Task Окончание_списания_с_ошибкой_пишется_с_причиной()
    {
        var log = new LineLog<GisMtWriteOffService>();
        var (sut, marks, _, _) = CreateSut(Result.Failure<string>("Честный знак отказал"), log: log);
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        marks.ExpiredMarks.Add(Mark("c1", "s1"));
        await marks.Save(Mark("c1", "s1"));

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Contains("отказал", result.Value.Error);
        Assert.Contains(
            log.Lines,
            line => line.Contains("завершено") && line.Contains("ошибки") && line.Contains("отказал"));
    }

    /// <summary>
    /// Отказанный Честным знаком акт возвращает марки в остаток, и следующий проход собирает
    /// по ним новый акт: старый документ не переотправляется, коды свободны.
    /// </summary>
    [Fact]
    public async Task После_отказа_Честного_знака_проход_создаёт_новый_акт()
    {
        var (sut, marks, receipts, signer) = CreateSut();
        var organization = Organization(autoWriteOff: true, sendWriteOff: true);
        var mark = Mark("c1", "s1");
        marks.ExpiredMarks.Add(mark);
        await marks.Save(mark);

        await receipts.Save(new GisMtReceiptEntity
        {
            Id = "old",
            OrganisationInn = organization.Inn,
            ProductGroup = "milk",
            ProductGroupId = 8,
            Status = GisMtReceiptStatus.Sent,
            GisMtDocumentId = "doc-old",
            GisMtStatus = GisMtCrptStatus.CheckedNotOk,
            GisMtMarksReleased = true,
            CreatedAt = UtcNow.AddDays(-1),
            Lines = [new GisMtReceiptLine { Cis = "c1", SGtin = "s1", Gtin = "04610000000001" }]
        });

        var result = await sut.Run(organization, UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, receipts.Saved.Count);
        var created = Assert.Single(receipts.Saved, receipt => receipt.GisMtDocumentId == "doc-1");
        Assert.Equal(GisMtReceiptStatus.Sent, created.Status);
        Assert.Contains("\"cis\":\"c1\"", Assert.Single(signer.Bodies));
    }

    private static GisMtReceiptEntity DraftWith(OrganizationEntity organization, params string[] cises) => new()
    {
        Id = "r1",
        OrganisationInn = organization.Inn,
        ProductGroup = "milk",
        ProductGroupId = 8,
        Status = GisMtReceiptStatus.Draft,
        CreatedAt = UtcNow.AddDays(-1),
        Lines = cises.Select(cis => new GisMtReceiptLine { Cis = cis, SGtin = cis, Gtin = "04610000000001" }).ToList()
    };

    private static (GisMtWriteOffService Sut, StubGisMtMarkRepository Marks, StubGisMtReceiptRepository Receipts, StubGisMtReceiptSigner Signer) CreateSut(
        Result<string>? createReceipt = null,
        FixedParameters? parameters = null,
        StubGisMtTrueApiClient? client = null,
        bool withToken = true,
        StubGisMtReceiptSigner? signer = null,
        StubGisMtRequestRepository? requests = null,
        StubGisMtMarkRepository? marks = null,
        LineLog<GisMtWriteOffService>? log = null)
    {
        client ??= new StubGisMtTrueApiClient { CreateReceiptResult = createReceipt ?? Result.Success("doc-1") };
        marks ??= new StubGisMtMarkRepository();
        var receipts = new StubGisMtReceiptRepository();
        signer ??= new StubGisMtReceiptSigner();
        requests ??= new StubGisMtRequestRepository();

        var state = new StubApplicationState();
        if (withToken)
            state.Tokens["1234567890"] = "token";

        var sut = new GisMtWriteOffService(
            client,
            marks,
            receipts,
            signer,
            requests,
            state,
            parameters ?? new FixedParameters(),
            log ?? new LineLog<GisMtWriteOffService>());

        return (sut, marks, receipts, signer);
    }

    private static OrganizationEntity Organization(bool autoWriteOff, bool sendWriteOff = false) => new()
    {
        Id = "o1",
        Name = "Орг",
        Inn = "1234567890",
        GisMtSettings = new OrganizationGisMtSettings
        {
            AutoWriteOff = autoWriteOff,
            SendWriteOff = sendWriteOff
        },
        TrueApiIntegrationSettings = new TrueApiIntegrationSettings
        {
            DigitalSignature = "thumb",
            Password = "pwd"
        },
        GisMtProductGroups = [new() { Code = 8, Name = "milk", GroupName = "Молочная продукция" }]
    };

    private sealed class FixedParameters : IParametersService
    {
        public Parameters Value { get; } = new();

        public Task<Parameters> Current() => Task.FromResult(Value);

        public Task<bool> Update(Parameters parameters) => Task.FromResult(true);
    }

    private static GisMtReceiptEntity Receipt(
        OrganizationEntity organization,
        string status,
        string documentId = "") => new()
    {
        Id = "r1",
        OrganisationInn = organization.Inn,
        ProductGroup = "milk",
        ProductGroupId = 8,
        Status = status,
        GisMtDocumentId = documentId,
        CreatedAt = UtcNow.AddDays(-1),
        Lines = [new GisMtReceiptLine { Cis = "c1", SGtin = "s1", Gtin = "04610000000001" }]
    };

    private static GisMtMarkEntity Mark(string cis, string sgtin) => new()
    {
        Id = sgtin,
        SGtin = sgtin,
        Cis = cis,
        Gtin = "04610000000001",
        Status = "INTRODUCED",
        Sold = false,
        ExpireDate = UtcNow.AddHours(-1),
        ProductGroup = "milk",
        ProductGroupId = 8,
        OrganisationInn = "1234567890"
    };
}
