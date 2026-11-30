import test from "node:test";
import assert from "node:assert/strict";
import {
    statisticsReportColumns,
    statisticsReportRows
} from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/markCheckStatistics/markCheckStatisticsReport.js";

const labels = {
    instanceName: "Имя инстанса",
    lastUpdated: "Обновлен",
    total: "Всего",
    onlineChecks: "Онлайн",
    offlineChecks: "Офлайн",
    successRate: "% успешно",
    offlineRate: "% офлайн"
};

test("строка статистики — числа и дата без подсветки", () => {
    const updated = new Date(2026, 10, 30, 9, 7);
    const rows = statisticsReportRows([{
        instanceName: "Касса",
        lastUpdated: updated.toISOString(),
        total: 10,
        successfulOnlineChecks: 7,
        successfulOfflineChecks: 0,
        successRatePercentage: 12.3,
        offlineRatePercentage: null
    }]);

    assert.deepEqual(rows, [{
        instanceName: "Касса",
        lastUpdated: "30.11.26 09:07",
        total: 10,
        online: 7,
        offline: 0,
        successRate: "12.30%",
        offlineRate: ""
    }]);
});

test("колонки статистики совпадают со списком, имя экранируется", () => {
    globalThis.webix = {
        template: {
            escape: (value) => String(value ?? "")
                .replace(/&/g, "&amp;")
                .replace(/</g, "&lt;")
                .replace(/>/g, "&gt;")
        }
    };

    const columns = statisticsReportColumns(labels);
    assert.deepEqual(columns.map((column) => [column.id, column.header]), [
        ["instanceName", "Имя инстанса"],
        ["lastUpdated", "Обновлен"],
        ["total", "Всего"],
        ["online", "Онлайн"],
        ["offline", "Офлайн"],
        ["successRate", "% успешно"],
        ["offlineRate", "% офлайн"]
    ]);
    assert.equal(columns[0].template({ instanceName: "A & B" }), "A &amp; B");
});
