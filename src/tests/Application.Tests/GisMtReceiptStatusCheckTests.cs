using Application.GisMt.Services;
using Domain.Configuration;
using Domain.Configuration.Interfaces;
using Domain.Entitys.Organization;
using Domain.GisMt;
using Domain.GisMt.Entity;
using Domain.TrueApiIntegration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Application.Tests;

public class GisMtReceiptStatusCheckTests
{
    private static readonly DateTime UtcNow = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Статус «проверяется» ложится на акт, марки остаются списанными: отказа ещё нет.
    /// </summary>
    [Fact]
    public async Task Статус_обработки_пишется_на_акт()
    {
        var client = new StubGisMtTrueApiClient();
        client.Documents["doc-1"] = """{"status":"IN_PROGRESS"}""";
        var (sut, marks, receipts, _) = CreateSut(client);
        await receipts.Save(Receipt());

        var result = await sut.CheckStatuses(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.StatusesChecked);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal("IN_PROGRESS", receipt.GisMtStatus);
        Assert.Equal("Проверяется", receipt.GisMtStatusLabel);
        Assert.Equal(UtcNow, receipt.GisMtStatusCheckedAt);
        Assert.True(marks.Store["s1"].Sold);
        Assert.Empty(marks.StateChanges);
    }

    /// <summary>
    /// Отказ ГИС МТ виден в карточке, а марки возвращаются в остаток.
    /// </summary>
    [Fact]
    public async Task Отказ_пишет_ошибки_и_снимает_пометку()
    {
        var client = new StubGisMtTrueApiClient();
        client.Documents["doc-1"] = """
            {"status":"CHECKED_NOT_OK","errors":["Код не найден"]}
            """;
        var (sut, marks, receipts, _) = CreateSut(client);
        await receipts.Save(Receipt());

        var result = await sut.CheckStatuses(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal("CHECKED_NOT_OK", receipt.GisMtStatus);
        Assert.Equal("Обработан с ошибками", receipt.GisMtStatusLabel);
        Assert.Equal("Код не найден", receipt.GisMtStatusText);
        Assert.True(receipt.GisMtMarksReleased);
        Assert.False(marks.Store["s1"].Sold);
        Assert.Contains(("s1", false), marks.StateChanges);
    }

    /// <summary>
    /// Отказ документа не возвращает в остаток код, который Честный знак уже вывел: иначе он попадёт
    /// в следующий документ и снова получит отказ «Недопустимый статус кода идентификации».
    /// </summary>
    [Fact]
    public async Task Выбывший_код_остаётся_списанным_после_отказа()
    {
        var client = new StubGisMtTrueApiClient();
        client.Documents["doc-1"] = """
            {"status":"CHECKED_NOT_OK","errors":["Недопустимый статус кода идентификации c1"]}
            """;
        client.CisStatusByCode["c1"] = "WITHDRAWN";

        var (sut, marks, receipts, _) = CreateSut(client);
        var receipt = Receipt();
        receipt.Lines =
        [
            new GisMtReceiptLine { Cis = "c1", SGtin = "s1", Gtin = "04610000000001" },
            new GisMtReceiptLine { Cis = "c2", SGtin = "s2", Gtin = "04610000000001" }
        ];
        await receipts.Save(receipt);
        marks.Store["s2"] = new GisMtMarkEntity
        {
            Id = "s2",
            SGtin = "s2",
            Cis = "c2",
            Gtin = "04610000000001",
            Status = "INTRODUCED",
            Sold = true,
            ExpireDate = UtcNow.AddHours(-1),
            ProductGroup = "milk",
            ProductGroupId = 8,
            OrganisationInn = "1234567890"
        };

        var result = await sut.CheckStatuses(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.True(marks.Store["s1"].Sold);
        Assert.False(marks.Store["s2"].Sold);
        Assert.True(receipts.Saved.Single().GisMtMarksReleased);
    }

    /// <summary>
    /// Ошибка запроса статуса не выдаёт себя за отказ: акт не меняется, марки остаются списанными.
    /// </summary>
    [Fact]
    public async Task Ошибка_запроса_статуса_не_меняет_акт()
    {
        var client = new StubGisMtTrueApiClient();
        client.DocumentInfoErrors["doc-1"] = "https://markirovka.crpt.ru/api/v4/true-api/doc/doc-1/info вернул 500: boom";
        var (sut, marks, receipts, _) = CreateSut(client);
        await receipts.Save(Receipt());

        var result = await sut.CheckStatuses(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Contains("вернул 500", result.Value.Error);
        var receipt = Assert.Single(receipts.Saved);
        Assert.Equal(string.Empty, receipt.GisMtStatus);
        Assert.Null(receipt.GisMtStatusCheckedAt);
        Assert.True(marks.Store["s1"].Sold);
    }

    /// <summary>
    /// Финальные акты сверху списка не занимают слот опроса: старый акт с пустым статусом
    /// проверяется, а финальные только считаются пропущенными.
    /// </summary>
    [Fact]
    public async Task Финальные_сверху_не_занимают_слот_опроса()
    {
        var client = new StubGisMtTrueApiClient();
        client.Documents["doc-old"] = """{"status":"IN_PROGRESS"}""";
        var (sut, _, receipts, _) = CreateSut(client);

        for (var index = 0; index < 25; index++)
        {
            await receipts.Save(PendingReceipt(
                $"f{index}",
                GisMtCrptStatus.CheckedOk,
                UtcNow.AddMinutes(-index)));
        }

        await receipts.Save(PendingReceipt("old", string.Empty, UtcNow.AddDays(-3)));

        var result = await sut.CheckStatuses(Organization(), UtcNow);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.StatusesAwaiting);
        Assert.Equal(1, result.Value.StatusesChecked);
        Assert.Equal(25, result.Value.StatusesSkippedFinal);
        Assert.Contains("doc-old", client.DocumentInfoCalls);
        Assert.DoesNotContain(
            client.DocumentInfoCalls,
            id => id.StartsWith("doc-f", StringComparison.Ordinal));
        Assert.Equal("IN_PROGRESS", receipts.Saved.Single(receipt => receipt.Id == "old").GisMtStatus);
    }

    /// <summary>
    /// Второй круг в ту же минуту не ходит в Честный знак: пауза между проверками одного акта.
    /// Отобранный акт при этом считается ожидающим, но не проверенным.
    /// </summary>
    [Fact]
    public async Task Повторный_опрос_в_минуту_не_ходит_в_ГИС_МТ()
    {
        var client = new StubGisMtTrueApiClient();
        client.Documents["doc-1"] = """{"status":"IN_PROGRESS"}""";
        var (sut, _, receipts, _) = CreateSut(client);
        await receipts.Save(Receipt());

        await sut.CheckStatuses(Organization(), UtcNow);
        var second = await sut.CheckStatuses(Organization(), UtcNow);

        Assert.True(second.IsSuccess);
        Assert.Equal(1, second.Value.StatusesAwaiting);
        Assert.Equal(0, second.Value.StatusesChecked);
        Assert.Single(client.DocumentInfoCalls);
    }

    /// <summary>
    /// Окончательный успешный статус больше не опрашивается.
    /// </summary>
    [Fact]
    public async Task Окончательный_статус_не_опрашивается_повторно()
    {
        var client = new StubGisMtTrueApiClient();
        client.Documents["doc-1"] = """{"status":"CHECKED_OK"}""";
        var (sut, marks, receipts, _) = CreateSut(client);
        await receipts.Save(Receipt());

        await sut.CheckStatuses(Organization(), UtcNow);
        var second = await sut.CheckStatuses(Organization(), UtcNow.AddMinutes(2));

        Assert.True(second.IsSuccess);
        Assert.Equal(0, second.Value.StatusesChecked);
        Assert.Single(client.DocumentInfoCalls);
        Assert.True(marks.Store["s1"].Sold);
    }

    /// <summary>
    /// Если снять пометку не удалось, следующий проход повторяет возврат без запроса статуса.
    /// </summary>
    [Fact]
    public async Task Ошибка_возврата_марок_повторяется_следующим_опросом()
    {
        var client = new StubGisMtTrueApiClient();
        client.Documents["doc-1"] = """
            {"status":"CHECKED_NOT_OK","errors":["Код не найден"]}
            """;
        var (sut, marks, receipts, _) = CreateSut(client);
        marks.RejectReleaseSgtin = "s1";
        await receipts.Save(Receipt());

        var first = await sut.CheckStatuses(Organization(), UtcNow);

        Assert.True(first.IsSuccess);
        Assert.Contains("не снята", first.Value.Error);
        var rejected = Assert.Single(receipts.Saved);
        Assert.Equal("CHECKED_NOT_OK", rejected.GisMtStatus);
        Assert.False(rejected.GisMtMarksReleased);
        Assert.True(marks.Store["s1"].Sold);

        marks.RejectReleaseSgtin = null;
        var second = await sut.CheckStatuses(Organization(), UtcNow.AddMinutes(2));

        Assert.True(second.IsSuccess);
        Assert.Empty(second.Value.Error);
        var released = Assert.Single(receipts.Saved);
        Assert.True(released.GisMtMarksReleased);
        Assert.False(marks.Store["s1"].Sold);
        Assert.Single(client.DocumentInfoCalls);
    }

    /// <summary>
    /// Проверка статуса попадает в журнал запросов ГИС МТ, как остальные вызовы True API.
    /// </summary>
    [Fact]
    public async Task Проверка_статуса_пишется_в_журнал()
    {
        var client = new StubGisMtTrueApiClient();
        client.Documents["doc-1"] = """{"status":"CHECKED_OK"}""";
        var (sut, _, receipts, requests) = CreateSut(client);
        await receipts.Save(Receipt());

        await sut.CheckStatuses(Organization(), UtcNow);

        var entry = Assert.Single(requests.Records, record => record.Method == "doc/info");
        Assert.True(entry.Completed);
        Assert.Contains("id=doc-1", entry.Parameters);
        Assert.Contains("\"status\":\"CHECKED_OK\"", entry.ResponseBody);
        Assert.Equal(string.Empty, entry.Error);
    }

    /// <summary>
    /// Ручная проверка из карточки не ждёт минутной паузы, а фоновая — ждёт.
    /// </summary>
    [Fact]
    public async Task Ручная_проверка_идёт_сразу_и_отказ_возвращает_ошибку()
    {
        var client = new StubGisMtTrueApiClient();
        client.Documents["doc-1"] = """{"status":"CHECKED_NOT_OK"}""";
        var (sut, marks, receipts, _) = CreateSut(client);
        var receipt = Receipt();
        receipt.GisMtStatusCheckedAt = UtcNow;
        await receipts.Save(receipt);

        var result = await sut.CheckStatus(Organization(), receipt, UtcNow, force: true);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
        Assert.Single(client.DocumentInfoCalls);
        Assert.False(marks.Store["s1"].Sold);
        Assert.Equal("CHECKED_NOT_OK", receipts.Saved.Single().GisMtStatus);
    }

    private static OrganizationEntity Organization() => new()
    {
        Id = "o1",
        Name = "Орг",
        Inn = "1234567890",
        GisMtSettings = new OrganizationGisMtSettings { AutoWriteOff = true, SendWriteOff = true },
        TrueApiIntegrationSettings = new TrueApiIntegrationSettings
        {
            DigitalSignature = "thumb",
            Password = "pwd"
        }
    };

    private static GisMtReceiptEntity Receipt() => new()
    {
        Id = "r1",
        OrganisationInn = "1234567890",
        ProductGroup = "milk",
        ProductGroupId = 8,
        Status = GisMtReceiptStatus.Sent,
        GisMtDocumentId = "doc-1",
        CreatedAt = UtcNow.AddDays(-1),
        Lines = [new GisMtReceiptLine { Cis = "c1", SGtin = "s1", Gtin = "04610000000001" }]
    };

    private static GisMtReceiptEntity PendingReceipt(
        string id,
        string gisMtStatus,
        DateTime createdAt) => new()
    {
        Id = id,
        OrganisationInn = "1234567890",
        ProductGroup = "milk",
        ProductGroupId = 8,
        Status = GisMtReceiptStatus.Sent,
        GisMtDocumentId = $"doc-{id}",
        GisMtStatus = gisMtStatus,
        CreatedAt = createdAt,
        Lines = [new GisMtReceiptLine { Cis = $"c-{id}", SGtin = $"s-{id}", Gtin = "04610000000001" }]
    };

    private static (GisMtWriteOffService Sut, StubGisMtMarkRepository Marks, StubGisMtReceiptRepository Receipts, StubGisMtRequestRepository Requests) CreateSut(
        StubGisMtTrueApiClient client)
    {
        var marks = new StubGisMtMarkRepository();
        var receipts = new StubGisMtReceiptRepository();
        var requests = new StubGisMtRequestRepository();
        var state = new StubApplicationState();
        state.Tokens["1234567890"] = "token";

        marks.Store["s1"] = new GisMtMarkEntity
        {
            Id = "s1",
            SGtin = "s1",
            Cis = "c1",
            Gtin = "04610000000001",
            Status = "INTRODUCED",
            Sold = true,
            ExpireDate = UtcNow.AddHours(-1),
            ProductGroup = "milk",
            ProductGroupId = 8,
            OrganisationInn = "1234567890"
        };

        var sut = new GisMtWriteOffService(
            client,
            marks,
            receipts,
            new StubGisMtReceiptSigner(),
            requests,
            state,
            new FixedParameters(),
            NullLogger<GisMtWriteOffService>.Instance);

        return (sut, marks, receipts, requests);
    }

    private sealed class FixedParameters : IParametersService
    {
        public Parameters Value { get; } = new();

        public Task<Parameters> Current() => Task.FromResult(Value);

        public Task<bool> Update(Parameters parameters) => Task.FromResult(true);
    }
}
