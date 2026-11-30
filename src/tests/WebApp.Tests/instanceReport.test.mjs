import test from "node:test";
import assert from "node:assert/strict";
import { instanceReportColumns, instanceReportRows } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/instanceMonitoring/instanceReport.js";

const labels = {
    instanceName: "Имя инстанса",
    hostAddress: "Web-адрес Fmu-Api",
    instanceGroup: "Группа",
    token: "Токен",
    instanceVersion: "Версия",
    instanceUpdatedAt: "Обновлен"
};

test("строка списка инстансов — обычный текст текущей страницы", () => {
    const updated = new Date(2026, 10, 30, 16, 5);
    const rows = instanceReportRows([{
        name: "Касса & <1>",
        address: "http://host",
        group: { name: "Магазин" },
        id: "token-1",
        version: "1.2",
        lastUpdated: updated.toISOString(),
        settingsModified: true,
        localModules: [{ address: "127.0.0.1" }]
    }]);

    assert.deepEqual(rows, [{
        name: "Касса & <1>",
        address: "http://host",
        group: "Магазин",
        token: "token-1",
        version: "1.2",
        updated: "30.11.26 16:05"
    }]);
});

test("в отчёте инстансов нет чекбокса и колонок модулей, имя экранируется", () => {
    globalThis.webix = {
        template: {
            escape: (value) => String(value ?? "")
                .replace(/&/g, "&amp;")
                .replace(/</g, "&lt;")
                .replace(/>/g, "&gt;")
        }
    };

    const columns = instanceReportColumns(labels);
    assert.deepEqual(columns.map((column) => column.id), [
        "name", "address", "group", "token", "version", "updated"
    ]);
    assert.equal(columns[0].header, "Имя инстанса");
    assert.equal(columns[0].template({ name: "Касса & <1>" }), "Касса &amp; &lt;1&gt;");
});
