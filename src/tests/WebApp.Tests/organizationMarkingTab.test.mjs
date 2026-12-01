import test from "node:test";
import assert from "node:assert/strict";
import {
    gisMtSettings,
    markingBody
} from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/organization/organizationMarkingTab.js";

test("маркировка разделена на подключение и товарные группы", () => {
    const body = markingBody(markingView(), [], {}, {}, {});
    const tabs = findById(body, "organizationMarkingTabs");

    assert.deepEqual(tabs.cells.map(cell => cell.header), ["Подключение", "Товарные группы"]);

    const labels = collect(body, element => element.view === "label" && typeof element.label === "string")
        .map(element => element.label);
    assert.ok(!labels.includes("ГИС МТ"));
    assert.ok(!labels.includes("Подключенные группы"));
});

test("в таблице групп остались код и название", () => {
    const body = markingBody(
        markingView(),
        [{ code: 8, name: "milk", groupName: "Молочная продукция" }],
        {},
        {}
    );

    const table = findById(body, "organizationGisMtGroupsTable");
    assert.deepEqual(table.columns.map(column => column.id), ["code", "groupName"]);
    assert.equal(table.columns[1].header, "Название");
});

test("настройки ГИС МТ стоят на вкладке маркировки", () => {
    const body = markingBody(markingView(), [], {}, {}, { writeOffTime: "05:30", documentsSyncDays: 3 });
    const text = JSON.stringify(body);

    assert.match(text, /Автоматическое списание просроченных/);
    assert.match(text, /Отправлять списание в ГИС МТ/);

    const clocks = collect(body, element => element.view === "datepicker");
    assert.equal(clocks.length, 2);
    assert.deepEqual(clocks.map(clock => clock.type), ["time", "time"]);
    assert.deepEqual(clocks.map(clock => clock.format), ["%H:%i", "%H:%i"]);

    const workOff = findById(body, "organizationGisMtWriteOffTime");
    assert.ok(workOff.value instanceof Date);
    assert.equal(workOff.stringResult, undefined);
    // Ширина поля не даёт обрезать подпись «Время загрузки остатков».
    assert.ok(workOff.width >= 220);
    assert.equal(workOff.value.getHours(), 5);
    assert.equal(workOff.value.getMinutes(), 30);
    const depth = findById(body, "organizationGisMtDocumentsSyncDays");
    assert.equal(depth.value, 3);
});

test("время из формы читается обратно в HH:mm", () => {
    globalThis.$$ = (id) => id === "organizationGisMtWriteOffTime"
        ? { getValue: () => new Date(2000, 0, 1, 5, 30, 0) }
        : null;

    assert.equal(markingView && gisMtSettings(markingView()).writeOffTime, "05:30");
});

test("настройки ГИС МТ читаются с формы", () => {
    const values = {
        organizationGisMtLoadDocuments: false,
        organizationGisMtAutoWriteOff: true,
        organizationGisMtSendWriteOff: false,
        organizationGisMtWriteOffTime: "05:30",
        organizationGisMtStockLoadTime: "01:15",
        organizationGisMtDocumentsPollInterval: 15,
        organizationGisMtDocumentsSyncDays: 3,
        organizationGisMtMarkRetentionDays: 100
    };
    globalThis.$$ = (id) => id in values ? { getValue: () => values[id] } : null;

    assert.deepEqual(gisMtSettings(markingView()), {
        loadDocuments: false,
        autoWriteOff: true,
        sendWriteOff: false,
        writeOffTime: "05:30",
        stockLoadTime: "01:15",
        documentsPollIntervalMinutes: 15,
        documentsSyncDays: 3,
        markRetentionDays: 100
    });
});

test("кнопка синхронизации МОД стоит на подключении и не сжимает форму", () => {
    const body = markingBody(markingView(), [], { enable: true }, {}, {});
    const button = findById(body, "organizationSyncMods");

    assert.equal(button.view, "button");
    assert.equal(button.value, "Синхронизировать МОД");
    assert.equal(button.disabled, false);
    assert.ok(button.width >= 220);

    const row = parentWithKey(body, "cols", button);
    assert.deepEqual(row.cols[1], {});
    assert.equal(JSON.stringify(findById(body, "organizationGisMtGroupsTable")).includes("organizationSyncMods"), false);

    const off = markingBody(markingView(), [], { enable: false }, {}, {});
    assert.equal(findById(off, "organizationSyncMods").disabled, true);
});

test("галка загрузки УПД включена, пока её не сняли", () => {
    const body = markingBody(markingView(), [], {}, {}, {});
    const load = findById(body, "organizationGisMtLoadDocuments");

    assert.equal(load.view, "checkbox");
    assert.equal(load.value, true);

    const off = markingBody(markingView(), [], {}, {}, { loadDocuments: false });
    assert.equal(findById(off, "organizationGisMtLoadDocuments").value, false);
});

function parentWithKey(config, key, child) {
    if (!config || typeof config !== "object")
        return null;

    if (Array.isArray(config[key]) && config[key].includes(child))
        return config;

    for (const value of Object.values(config)) {
        const nested = Array.isArray(value) ? value : [value];
        for (const item of nested) {
            const found = parentWithKey(item, key, child);
            if (found)
                return found;
        }
    }

    return null;
}

function findById(config, id) {
    return collect(config, element => element.id === id)[0] ?? null;
}

function collect(config, match) {
    const found = [];
    if (!config || typeof config !== "object")
        return found;

    if (match(config) && !Array.isArray(config))
        found.push(config);

    for (const value of Object.values(config)) {
        if (Array.isArray(value)) {
            for (const item of value)
                found.push(...collect(item, match));
        } else if (value && typeof value === "object") {
            found.push(...collect(value, match));
        }
    }

    return found;
}

function markingView() {
    return {
        LABELS: {
            trueApiSection: "True API",
            trueApiEnable: "Использовать",
            LoadToken: "Получить токен",
            connectionTab: "Подключение",
            enterprisesTab: "Товарные группы",
            gisMtTab: "Подключенные группы",
            gisMtGroupCode: "Код",
            gisMtGroupName: "Название",
            gisMtGroupTitle: "Название группы",
            gisMtSettingsSection: "ГИС МТ",
            gisMtLoadDocuments: "Загружать УПД",
            gisMtAutoWriteOff: "Автоматическое списание просроченных",
            gisMtSendWriteOff: "Отправлять списание в ГИС МТ",
            gisMtWriteOffTime: "Время списания",
            gisMtStockLoadTime: "Время загрузки остатков",
            gisMtDocumentsPollInterval: "Интервал опроса УПД (минуты)",
            gisMtDocumentsSyncDays: "Глубина УПД (дней)",
            gisMtMarkRetentionDays: "Срок хранения невалидных марок (дней)",
            syncMods: "Синхронизировать МОД"
        },
        NAMES: {
            trueApiTab: "organizationTrueApiTab",
            markingTabs: "organizationMarkingTabs",
            enable: "TrueApiIntegrationEnable",
            trueApiSection: "organizationTrueApiSection",
            loadToken: "loadTrueApiToken",
            trueApiTokenStatus: "organizationTrueApiTokenStatus",
            gisMtGroupsTable: "organizationGisMtGroupsTable",
            gisMtLoadDocuments: "organizationGisMtLoadDocuments",
            gisMtAutoWriteOff: "organizationGisMtAutoWriteOff",
            gisMtSendWriteOff: "organizationGisMtSendWriteOff",
            gisMtWriteOffTime: "organizationGisMtWriteOffTime",
            gisMtStockLoadTime: "organizationGisMtStockLoadTime",
            gisMtDocumentsPollInterval: "organizationGisMtDocumentsPollInterval",
            gisMtDocumentsSyncDays: "organizationGisMtDocumentsSyncDays",
            gisMtMarkRetentionDays: "organizationGisMtMarkRetentionDays",
            syncMods: "organizationSyncMods"
        }
    };
}
