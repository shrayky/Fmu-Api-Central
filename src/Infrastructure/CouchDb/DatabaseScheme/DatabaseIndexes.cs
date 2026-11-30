using CouchDb.Models;
using CouchDb.Repositories;

namespace CouchDb.DatabaseScheme;

public class DatabaseIndexes
{
    public static Dictionary<string, CouchDbIndexDefinition[]> DatabaseIndexSchema()
    {
        return new Dictionary<string, CouchDbIndexDefinition[]>
            {
                { DatabaseNames.Users, UsersIndexSchema() },
                { DatabaseNames.Instance, InstanceIndexSchema() },
                { DatabaseNames.InstanceGroup, InstanceGroupIndexSchema() },
                { DatabaseNames.SettingsSchema, SettingsSchemaIndexSchema() },
                { DatabaseNames.Organization, OrganizationIndexSchema() },
                { DatabaseNames.SoftwareUpdateFiles, SoftwareUpdateFilesSchema() },
                { DatabaseNames.MarkCheckingStatistic, MarkCheckingStatisticIndexSchema() },
                { DatabaseNames.GisMtDocuments, GisMtDocumentsIndexSchema() },
                { DatabaseNames.AlertTemplates, AlertTemplatesIndexSchema() },
                { DatabaseNames.CrptViolations, CrptViolationsIndexSchema() },
                { DatabaseNames.VetisIncoming, VetisIncomingIndexSchema() },
                { DatabaseNames.VetisApplications, VetisApplicationsIndexSchema() },
                { DatabaseNames.EtrnIncoming, EtrnIncomingIndexSchema() },
                { DatabaseNames.EtrnRequests, EtrnRequestsIndexSchema() },
                { DatabaseNames.GisMtReceipts, GisMtReceiptsIndexSchema() },
                { DatabaseNames.GisMtRequests, GisMtRequestsIndexSchema() }
            };
    }

    private static CouchDbIndexDefinition[] EtrnIncomingIndexSchema() =>
        [
            new("id-idx", new(["data.id"]), EtrnIncomingQuery.DesignDoc),
            new("sort-at-idx", new(["data.sortAt"]), EtrnIncomingQuery.DesignDoc),
            new(EtrnIncomingQuery.StaleIndex().Name, new(EtrnIncomingQuery.StaleIndex().Fields), EtrnIncomingQuery.DesignDoc),
            ..EtrnIncomingQuery.SalePointIndexes().Select(index =>
                new CouchDbIndexDefinition(index.Name, new(index.Fields), EtrnIncomingQuery.DesignDoc)),
            ..EtrnIncomingQuery.FilterIndexes().Select(index =>
                new CouchDbIndexDefinition(index.Name, new(index.Fields), EtrnIncomingQuery.DesignDoc))
        ];

    private static CouchDbIndexDefinition[] EtrnRequestsIndexSchema() =>
        [
            new("created-at-idx", new(["data.createdAt"]), EtrnRequestQuery.DesignDoc),
            new("completed-created-at-idx", new(["data.completed", "data.createdAt"]), EtrnRequestQuery.DesignDoc),
            ..EtrnRequestQuery.FilterIndexes().Select(index =>
                new CouchDbIndexDefinition(index.Name, new(index.Fields), EtrnRequestQuery.DesignDoc))
        ];

    private static CouchDbIndexDefinition[] VetisIncomingIndexSchema() =>
        [
            new("sort-at-idx", new(["data.sortAt"])),
            new("status-id-idx", new(["data.status", "data.id"]), VetisIncomingQuery.DesignDoc),
            new("id-idx", new(["data.id"]), VetisIncomingQuery.DesignDoc),
            new(VetisIncomingQuery.OldestIndex().Name, new(VetisIncomingQuery.OldestIndex().Fields), VetisIncomingQuery.DesignDoc),
            ..VetisIncomingQuery.SalePointIndexes().Select(index =>
                new CouchDbIndexDefinition(index.Name, new(index.Fields), VetisIncomingQuery.DesignDoc)),
            ..VetisIncomingQuery.FilterIndexes().Select(index =>
                new CouchDbIndexDefinition(index.Name, new(index.Fields), VetisIncomingQuery.DesignDoc))
        ];

    private static CouchDbIndexDefinition[] VetisApplicationsIndexSchema() =>
        [
            new("created-at-idx", new(["data.createdAt"])),
            new("completed-created-at-idx", new(["data.completed", "data.createdAt"])),
            ..VetisApplicationQuery.FilterIndexes().Select(index =>
                new CouchDbIndexDefinition(index.Name, new(index.Fields), VetisApplicationQuery.DesignDoc))
        ];

    private static CouchDbIndexDefinition[] UsersIndexSchema() =>
        [
            new("id-idx", new(["data.id"])),
            new("name-idx", new(["data.name"])),
        ];

    private static CouchDbIndexDefinition[] InstanceIndexSchema() =>
        [
            new("name-idx", new(["data.markId"])),
            new("updated-at-idx", new(["data.updatedAt"])),
            new("group-id-idx", new(["data.groupId"])),
        ];

    private static CouchDbIndexDefinition[] InstanceGroupIndexSchema() =>
        [
            new("name-idx", new(["data.name"])),
            new("settings-schema-id-idx", new(["data.settingsSchemaId"])),
        ];

    private static CouchDbIndexDefinition[] SettingsSchemaIndexSchema() =>
        [
            new("name-idx", new(["data.name"])),
        ];

    private static CouchDbIndexDefinition[] OrganizationIndexSchema() =>
        [
            new("name-idx", new(["data.name"])),
            new("inn-idx", new(["data.inn"])),
        ];

    private static CouchDbIndexDefinition[] SoftwareUpdateFilesSchema() =>
        [
            new("updated-at-idx", new(["data.updatedAt"])),

            new("max-update-by-version-assemly-idx", new(["data.os", "data.architecture", "data.version", "data.assembly"])),

            new("max-update-by-version-idx", new(["data.os", "data.architecture", "data.version"]))
        ];

    private static CouchDbIndexDefinition[] MarkCheckingStatisticIndexSchema() =>
        [
            new("date-idx", new(["data.date"])),
            new("node-id-idx", new(["data.nodeId"])),
        ];

    private static CouchDbIndexDefinition[] GisMtDocumentsIndexSchema() =>
        [
            new("gis-mt-doc-number-idx", new(["data.number"])),
            new("gis-mt-doc-loaded-at-idx", new(["data.loadedAt"])),
            new("gis-mt-doc-inn-loaded-at-idx", new(["data.organisationInn", "data.loadedAt"])),
            new("gis-mt-doc-inn-status-loaded-at-idx", new(["data.organisationInn", "data.status", "data.loadedAt"])),
            new("gis-mt-doc-status-loaded-at-idx", new(["data.status", "data.loadedAt"])),
        ];

    private static CouchDbIndexDefinition[] AlertTemplatesIndexSchema() =>
        [
            new("name-idx", new(["data.name"])),
        ];

    private static CouchDbIndexDefinition[] CrptViolationsIndexSchema() =>
        [
            new("inn-idx", new(["data.inn"])),
            new("date-idx", new(["data.date"])),
            new("inn-date-idx", new(["data.inn", "data.date"])),
        ];

    private static CouchDbIndexDefinition[] GisMtReceiptsIndexSchema() =>
        [
            new("receipt-created-at-idx", new(["data.createdAt"])),
            new("receipt-inn-status-created-at-idx", new(["data.organisationInn", "data.status", "data.createdAt"])),
            new("receipt-inn-created-at-idx", new(["data.organisationInn", "data.createdAt"])),
            new("receipt-status-created-at-idx", new(["data.status", "data.createdAt"])),
            new("receipt-status-idx", new(["data.status"])),
        ];

    private static CouchDbIndexDefinition[] GisMtRequestsIndexSchema() =>
        [
            new("request-created-at-idx", new(["data.createdAt"])),
            new("request-completed-created-at-idx", new(["data.completed", "data.createdAt"])),
            new("request-inn-created-at-idx", new(["data.organizationId", "data.createdAt"])),
            new("request-inn-completed-created-at-idx", new(["data.organizationId", "data.completed", "data.createdAt"])),
            new("request-method-created-at-idx", new(["data.method", "data.createdAt"])),
            new("request-inn-method-created-at-idx", new(["data.organizationId", "data.method", "data.createdAt"])),
            new("request-method-completed-created-at-idx", new(["data.method", "data.completed", "data.createdAt"])),
            new("request-inn-method-completed-created-at-idx", new(["data.organizationId", "data.method", "data.completed", "data.createdAt"])),
        ];
}
