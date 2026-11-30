import test from "node:test";
import assert from "node:assert/strict";
import { marksBody } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtMarksTab.js";
import { dateTime } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtFormat.js";

test("выпадающий список товарных групп шире поля отбора", () => {
    const body = marksBody(marksView());
    const control = findById(body, marksView().NAMES.marksGroup);

    assert.equal(control.view, "richselect");
    assert.equal(control.label, "Товарная группа");
    // Список не подстраивается под поле: иначе «Консервированные» упирается в правый край.
    assert.equal(control.options.fitMaster, false);
    assert.ok(
        control.options.width > control.width - control.labelWidth,
        "ширина списка должна быть больше ширины поля под названием"
    );
});

test("остатки показывают КМ и дату загрузки, без GTIN и sGTIN", () => {
    globalThis.webix = {
        template: {
            escape: (value) => String(value ?? "")
                .replace(/&/g, "&amp;")
                .replace(/</g, "&lt;")
                .replace(/>/g, "&gt;")
        }
    };

    const body = marksBody(marksView());
    const table = findById(body, "gisMtMarksTable");
    const ids = table.columns.map((column) => column.id);

    assert.deepEqual(ids, ["name", "cis", "status", "expireDate", "infoLoadedAt"]);

    const km = table.columns.find((column) => column.id === "cis");
    assert.equal(km.header, "КМ");
    assert.equal(km.template({ cis: "0104&15<21>x" }), "0104&amp;15&lt;21&gt;x");

    const loaded = table.columns.find((column) => column.id === "infoLoadedAt");
    assert.equal(loaded.header, "Загружено");
    assert.equal(loaded.template({ infoLoadedAt: "2026-11-30T04:15:00Z" }), dateTime("2026-11-30T04:15:00Z"));
});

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

function marksView() {
    return {
        LABELS: {
            organization: "Организация",
            productGroup: "Товарная группа",
            expired: "Просрочен",
            introduced: "В обороте",
            markName: "Название",
            markStatus: "Статус",
            gtin: "GTIN",
            sgtin: "sGTIN",
            km: "КМ",
            loadedAt: "Загружено",
            expireDate: "Срок годности",
            allGroups: "Все группы",
            allOrganizations: "Все организации",
            markSearchHint: "Поиск по sGTIN / КИ"
        },
        NAMES: {
            marksInn: "gisMtMarksInn",
            marksGroup: "gisMtMarksGroup",
            marksExpired: "gisMtMarksExpired",
            marksIntroduced: "gisMtMarksIntroduced",
            marksSearch: "gisMtMarksSearch"
        }
    };
}
