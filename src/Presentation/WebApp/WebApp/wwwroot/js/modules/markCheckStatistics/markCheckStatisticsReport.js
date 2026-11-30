import { reportCell, reportStamp } from "../reports/reportText.js";

export function statisticsReportRows(records) {
    return (records || []).map((row) => ({
        instanceName: row?.instanceName || "",
        lastUpdated: reportStamp(row?.lastUpdated),
        total: row?.total ?? "",
        online: row?.successfulOnlineChecks ?? "",
        offline: row?.successfulOfflineChecks ?? "",
        successRate: percent(row?.successRatePercentage),
        offlineRate: percent(row?.offlineRatePercentage)
    }));
}

export function statisticsReportColumns(labels) {
    return [
        { id: "instanceName", header: labels.instanceName, fillspace: true, template: (row) => reportCell(row.instanceName) },
        { id: "lastUpdated", header: labels.lastUpdated, width: 140 },
        { id: "total", header: labels.total, width: 90 },
        { id: "online", header: labels.onlineChecks, width: 90 },
        { id: "offline", header: labels.offlineChecks, width: 90 },
        { id: "successRate", header: labels.successRate, width: 110 },
        { id: "offlineRate", header: labels.offlineRate, width: 110 }
    ];
}

function percent(value) {
    if (value == null || Number.isNaN(Number(value)))
        return "";

    return `${Number(value).toFixed(2)}%`;
}
