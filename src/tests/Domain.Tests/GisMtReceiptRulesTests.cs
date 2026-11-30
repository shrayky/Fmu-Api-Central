using Domain.GisMt;
using Domain.GisMt.Entity;

namespace Domain.Tests;

public class GisMtReceiptRulesTests
{
    private static readonly DateTime UtcNow = new(2026, 11, 18, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void В_акт_попадает_только_просроченная_непроданная_марка_в_обороте()
    {
        var expired = Mark("c1", "s1");
        var notExpired = Mark("c2", "s2", expireDate: UtcNow.AddHours(1));
        var sold = Mark("c3", "s3", sold: true);
        var otherStatus = Mark("c4", "s4", status: "RETIRED");
        var reserved = Mark("c5", "s5");
        var emptyCis = Mark("", "s6");

        var receipts = GisMtReceiptRules.Take(
            [expired, notExpired, sold, otherStatus, reserved, emptyCis],
            ["c5"],
            UtcNow,
            10000);

        var receipt = Assert.Single(receipts);
        var line = Assert.Single(receipt.Lines);
        Assert.Equal("c1", line.Cis);
        Assert.Equal("s1", line.SGtin);
        Assert.Equal("milk", receipt.ProductGroup);
        Assert.Equal(8, receipt.ProductGroupId);
        Assert.Equal("LK_RECEIPT", receipt.Kind);
        Assert.Equal("EXPIRATION", receipt.Reason);
        Assert.Equal(GisMtReceiptStatus.Draft, receipt.Status);
        Assert.Equal(UtcNow, receipt.CreatedAt);
        Assert.Equal(32, receipt.Id.Length);
        Assert.DoesNotContain('-', receipt.Id);
    }

    [Fact]
    public void Без_sGTIN_марка_помечается_по_КИ()
    {
        var receipt = GisMtReceiptRules.Take([Mark("c1", "")], [], UtcNow, 10000)[0];

        var ids = GisMtReceiptRules.BeginSend(receipt);

        Assert.Equal(["c1"], ids);
    }

    [Fact]
    public void sGTIN_остаётся_идентификатором_марки_когда_он_есть()
    {
        var receipt = GisMtReceiptRules.Take([Mark("c1", "s1")], [], UtcNow, 10000)[0];

        var ids = GisMtReceiptRules.BeginSend(receipt);

        Assert.Equal(["s1"], ids);
    }

    [Theory]
    [InlineData(GisMtReceiptStatus.Sending, "doc-1", true)]
    [InlineData(GisMtReceiptStatus.Sending, "", false)]
    [InlineData(GisMtReceiptStatus.Draft, "doc-1", false)]
    [InlineData(GisMtReceiptStatus.Error, "doc-1", false)]
    [InlineData(GisMtReceiptStatus.Sent, "doc-1", false)]
    public void Дописывать_можно_только_отправляемый_акт_с_номером_документа(
        string status,
        string documentId,
        bool expected)
    {
        var receipt = GisMtReceiptRules.Take([Mark("c1", "s1")], [], UtcNow, 10000)[0];
        receipt.Status = status;
        receipt.GisMtDocumentId = documentId;

        Assert.Equal(expected, GisMtReceiptRules.CanFinish(receipt));
    }

    [Fact]
    public void В_строку_акта_попадает_срок_годности_марки()
    {
        var receipt = GisMtReceiptRules.Take([Mark("c1", "s1")], [], UtcNow, 10000)[0];

        var line = Assert.Single(receipt.Lines);

        Assert.Equal(UtcNow.AddHours(-1), line.ExpireDate);
    }

    [Fact]
    public void Размер_акта_режет_просроченные_марки_одной_группы()
    {
        var marks = new[] { Mark("c1", "s1"), Mark("c2", "s2"), Mark("c3", "s3") };

        var split = GisMtReceiptRules.Take(marks, [], UtcNow, maxLines: 2);
        var whole = GisMtReceiptRules.Take(marks, [], UtcNow, maxLines: 10000);

        Assert.Equal(2, split.Count);
        Assert.Equal(2, split[0].Lines.Count);
        Assert.Single(split[1].Lines);
        var one = Assert.Single(whole);
        Assert.Equal(3, one.Lines.Count);
    }

    [Fact]
    public void Пятьсот_одна_марка_одной_группы_дают_два_акта()
    {
        var marks = Enumerable.Range(0, 501).Select(i => Mark($"c{i}", $"s{i}")).ToList();

        var receipts = GisMtReceiptRules.Take(marks, [], UtcNow, 500);

        Assert.Equal(2, receipts.Count);
        Assert.Equal(500, receipts[0].Lines.Count);
        Assert.Single(receipts[1].Lines);
    }

    [Fact]
    public void Две_товарные_группы_дают_два_акта()
    {
        var milk = Mark("c1", "s1");
        var water = Mark("c2", "s2", productGroup: "water", productGroupId: 12);

        var receipts = GisMtReceiptRules.Take([milk, water], [], UtcNow, 10000);

        Assert.Equal(2, receipts.Count);
        Assert.Equal(["milk", "water"], receipts.Select(r => r.ProductGroup).OrderBy(g => g));
    }

    [Fact]
    public void Отправка_ошибка_и_успех_меняют_только_статус()
    {
        var receipt = GisMtReceiptRules.Take([Mark("c1", "s1"), Mark("c2", "s2")], [], UtcNow, 10000)[0];

        var sent = GisMtReceiptRules.BeginSend(receipt);

        Assert.Equal(GisMtReceiptStatus.Sending, receipt.Status);
        Assert.Equal(["s1", "s2"], sent);

        GisMtReceiptRules.Fail(receipt, new string('x', 400));

        Assert.Equal(GisMtReceiptStatus.Error, receipt.Status);
        Assert.Equal(300, receipt.Error.Length);
        Assert.Equal(2, receipt.Lines.Count);

        GisMtReceiptRules.Complete(receipt, "doc-1");

        Assert.Equal(GisMtReceiptStatus.Sent, receipt.Status);
        Assert.Equal("doc-1", receipt.GisMtDocumentId);
        Assert.Equal(2, receipt.Lines.Count);
    }

    [Theory]
    [InlineData(GisMtReceiptStatus.Draft, true)]
    [InlineData(GisMtReceiptStatus.Sending, false)]
    [InlineData(GisMtReceiptStatus.Sent, false)]
    [InlineData(GisMtReceiptStatus.Error, false)]
    public void Отправлять_можно_только_черновик(string status, bool expected)
    {
        var receipt = GisMtReceiptRules.Take([Mark("c1", "s1")], [], UtcNow, 10000)[0];
        receipt.Status = status;

        Assert.Equal(expected, GisMtReceiptRules.CanSend(receipt));
    }

    [Theory]
    [InlineData(GisMtReceiptStatus.Draft, false)]
    [InlineData(GisMtReceiptStatus.Sending, false)]
    [InlineData(GisMtReceiptStatus.Sent, false)]
    [InlineData(GisMtReceiptStatus.Error, true)]
    public void Возвращать_в_черновик_можно_только_акт_с_ошибкой(string status, bool expected)
    {
        var receipt = GisMtReceiptRules.Take([Mark("c1", "s1")], [], UtcNow, 10000)[0];
        receipt.Status = status;

        Assert.Equal(expected, GisMtReceiptRules.CanReturn(receipt));
    }

    [Fact]
    public void Возврат_в_черновик_снимает_текст_прошлой_ошибки()
    {
        var receipt = GisMtReceiptRules.Take([Mark("c1", "s1")], [], UtcNow, 10000)[0];
        GisMtReceiptRules.Fail(receipt, "Отправка прервана остановкой процесса");

        GisMtReceiptRules.Return(receipt);

        Assert.Equal(GisMtReceiptStatus.Draft, receipt.Status);
        Assert.Equal(string.Empty, receipt.Error);
        Assert.Equal(1, receipt.Lines.Count);
    }

    [Theory]
    [InlineData(GisMtReceiptStatus.Draft, "Черновик")]
    [InlineData(GisMtReceiptStatus.Sending, "Отправляется")]
    [InlineData(GisMtReceiptStatus.Sent, "Отправлен")]
    [InlineData(GisMtReceiptStatus.Error, "Ошибка")]
    public void Статус_акта_имеет_русскую_подпись(string status, string label)
    {
        Assert.Equal(label, GisMtReceiptStatus.Label(status));
    }

    private static GisMtMarkEntity Mark(
        string cis,
        string sGtin,
        DateTime? expireDate = null,
        bool sold = false,
        string status = "INTRODUCED",
        string productGroup = "milk",
        int productGroupId = 8) => new()
    {
        Cis = cis,
        SGtin = sGtin,
        Gtin = "04610000000001",
        Status = status,
        Sold = sold,
        ExpireDate = expireDate ?? UtcNow.AddHours(-1),
        ProductGroup = productGroup,
        ProductGroupId = productGroupId,
        OrganisationInn = "7700000000"
    };
}
