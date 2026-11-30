namespace CouchDb.DatabaseScheme;

public class DatabaseNames
{
    public const string Users = "fmu-api-central-users";
    public const string Instance = "fmu-api-central-instance";
    public const string InstanceGroup = "fmu-api-central-instance-group";
    public const string SettingsSchema = "fmu-api-central-settings-schema";
    public const string Organization = "fmu-api-central-organization";
    public const string SoftwareUpdateFiles = "fmu-api-central-software-update-files";
    public const string MarkCheckingStatistic = "fmu-api-central-mark-checking-statistic";
    public const string GisMtDocuments = "fmu-api-central-gismt-documents";
    public const string AlertTemplates = "fmu-api-central-alert-templates";
    public const string CrptViolations = "fmu-api-central-crpt-violations";
    public const string VetisIncoming = "fmu-api-central-vetis-incoming";
    public const string VetisApplications = "fmu-api-central-vetis-applications";
    public const string EtrnIncoming = "fmu-api-central-etrn-incoming";
    public const string EtrnRequests = "fmu-api-central-etrn-requests";
    public const string GisMtReceipts = "fmu-api-central-gismt-receipts";
    public const string GisMtRequests = "fmu-api-central-gismt-requests";

    public static string[] All() => [Users, Instance, InstanceGroup, SettingsSchema, Organization, SoftwareUpdateFiles, MarkCheckingStatistic, GisMtDocuments, AlertTemplates, CrptViolations, VetisIncoming, VetisApplications, EtrnIncoming, EtrnRequests, GisMtReceipts, GisMtRequests];

    public static string[] ExcludedFromExport() => [Users, SoftwareUpdateFiles, MarkCheckingStatistic, GisMtDocuments, CrptViolations, VetisIncoming, VetisApplications, EtrnIncoming, EtrnRequests, GisMtReceipts, GisMtRequests];
}
