import { reportCell, reportStamp } from "../reports/reportText.js";

export function instanceReportRows(records) {
    return (records || []).map((row) => ({
        name: row?.name || "",
        address: row?.address || "",
        group: row?.group?.name || "",
        token: row?.id || "",
        version: row?.version || "",
        updated: reportStamp(row?.lastUpdated)
    }));
}

export function instanceReportColumns(labels) {
    return [
        { id: "name", header: labels.instanceName, fillspace: true, template: (row) => reportCell(row.name) },
        { id: "address", header: labels.hostAddress, fillspace: true, template: (row) => reportCell(row.address) },
        { id: "group", header: labels.instanceGroup, width: 160, template: (row) => reportCell(row.group) },
        { id: "token", header: labels.token, fillspace: true, template: (row) => reportCell(row.token) },
        { id: "version", header: labels.instanceVersion, width: 120, template: (row) => reportCell(row.version) },
        { id: "updated", header: labels.instanceUpdatedAt, width: 140 }
    ];
}
