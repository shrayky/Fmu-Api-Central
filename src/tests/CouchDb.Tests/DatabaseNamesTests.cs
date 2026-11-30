using CouchDb.DatabaseScheme;

namespace CouchDb.Tests;

public class DatabaseNamesTests
{
    /// <summary>
    /// Акты и журнал входят в список баз и не выгружаются в дамп.
    /// </summary>
    [Fact]
    public void Акты_и_журнал_входят_в_список_и_в_исключения_экспорта()
    {
        var all = DatabaseNames.All();
        var exported = DatabaseNames.ExcludedFromExport();

        Assert.Contains("fmu-api-central-gismt-receipts", all);
        Assert.Contains("fmu-api-central-gismt-requests", all);

        Assert.Contains(DatabaseNames.GisMtReceipts, exported);
        Assert.Contains(DatabaseNames.GisMtRequests, exported);
    }

    /// <summary>
    /// Экран актов и журнала фильтрует по этим полям — без mango-индекса CouchDB сканирует всю базу.
    /// </summary>
    [Fact]
    public void Схема_содержит_индексы_актов_и_журнала()
    {
        var schema = DatabaseIndexes.DatabaseIndexSchema();

        Assert.True(schema.ContainsKey(DatabaseNames.GisMtReceipts));
        var receiptFields = schema[DatabaseNames.GisMtReceipts]
            .SelectMany(index => index.Index.Fields)
            .ToArray();
        Assert.Contains("data.organisationInn", receiptFields);
        Assert.Contains("data.status", receiptFields);
        Assert.Contains("data.createdAt", receiptFields);

        Assert.True(schema.ContainsKey(DatabaseNames.GisMtRequests));
        var requestFields = schema[DatabaseNames.GisMtRequests]
            .SelectMany(index => index.Index.Fields)
            .ToArray();
        Assert.Contains("data.createdAt", requestFields);
    }

    /// <summary>
    /// Сортировка документов без индекса по тем же полям отвечает no_usable_index.
    /// </summary>
    [Fact]
    public void Схема_покрывает_сортировки_документов()
    {
        var schema = DatabaseIndexes.DatabaseIndexSchema();

        var documentFields = schema[DatabaseNames.GisMtDocuments]
            .SelectMany(index => index.Index.Fields)
            .ToArray();
        Assert.Contains("data.organisationInn", documentFields);
        Assert.Contains("data.status", documentFields);
        Assert.Contains("data.loadedAt", documentFields);
    }
}
