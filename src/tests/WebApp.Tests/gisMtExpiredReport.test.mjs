import test from "node:test";
import assert from "node:assert/strict";
import {
    expiredReportAction,
    expiredReportMenu,
    markColumns,
    markRows,
    pageLabel,
    reportHeaderLines,
    reportPreamble,
    summaryRows
} from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtExpiredReport.js";
import { dateOnly } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtFormat.js";

const organizations = [
    {
        id: "7701",
        name: "Фирма",
        groups: [{ id: "water", value: "Вода" }]
    }
];

test("меню открывает краткий и полный отчёт, а не печать", () => {
    const menu = expiredReportMenu({
        reports: "Отчеты",
        reportShort: "Марки с истекшим сроком годности (кратко)",
        reportFull: "Марки с истекшим сроком годности (полный)"
    });

    assert.deepEqual(menu.submenu, [
        { id: "reports:short", value: "Марки с истекшим сроком годности (кратко)" },
        { id: "reports:full", value: "Марки с истекшим сроком годности (полный)" }
    ]);
    assert.deepEqual(expiredReportAction("reports:short"), { kind: "totals" });
    assert.deepEqual(expiredReportAction("reports:full"), { kind: "marks" });
    assert.equal(expiredReportAction("reports"), null);
});

test("шапка отчёта содержит имя, дату и отбор", () => {
    assert.deepEqual(
        reportHeaderLines("Марки с истекшим сроком годности (кратко)", "30.11.2026 15:40", "", ""),
        [
            ["Отчет", "Марки с истекшим сроком годности (кратко)"],
            ["Дата формирования", "30.11.2026 15:40"],
            ["Организация", "Все организации"],
            ["Товарная группа", "Все группы"]
        ]);

    const full = reportHeaderLines(
        "Марки с истекшим сроком годности (полный)",
        "30.11.2026 15:40",
        "Фирма",
        "Вода",
        12);

    assert.equal(full[2][1], "Фирма");
    assert.equal(full[3][1], "Вода");
    assert.deepEqual(full[4], ["Марок", "12"]);
});

test("подпись страницы группы показывает диапазон, а не всю группу", () => {
    assert.equal(pageLabel(0, 50, 120), "1–50 из 120");
    assert.equal(pageLabel(50, 20, 70), "51–70 из 70");
    assert.equal(pageLabel(0, 0, 0), "Нет марок");
});

test("шапка краткого отчёта идёт над таблицей, а не её строками", () => {
    const text = reportPreamble([
        ["Отчет", "Марки с истекшим сроком годности (кратко)"],
        ["Дата формирования", "30.11.2026 16:30"],
        ["Организация", "Все организации"],
        ["Товарная группа", "Все группы"]
    ]);

    assert.equal(text, [
        "Отчет: Марки с истекшим сроком годности (кратко)",
        "Дата формирования: 30.11.2026 16:30",
        "Организация: Все организации",
        "Товарная группа: Все группы"
    ].join("\n"));
});

test("краткий отчёт называет организацию и группу", () => {
    const rows = summaryRows(
        [{ organisationInn: "7701", productGroup: "water", count: 4 }],
        organizations);

    assert.deepEqual(rows, [{
        organisationInn: "7701",
        productGroupId: "water",
        organization: "Фирма",
        productGroup: "Вода",
        count: 4
    }]);
});

test("код марки в таблице отчёта экранируется", () => {
    globalThis.webix = {
        template: {
            escape: (value) => String(value ?? "")
                .replace(/&/g, "&amp;")
                .replace(/</g, "&lt;")
                .replace(/>/g, "&gt;")
        }
    };
    const code = markColumns({
        reportOrganization: "Организация",
        productGroup: "Товарная группа",
        reportName: "Название",
        reportCode: "Код",
        expireDate: "Срок годности"
    }).find((column) => column.id === "code");

    assert.equal(code.template({ code: "0104&15<21>x" }), "0104&amp;15&lt;21&gt;x");
});

test("полный отчёт показывает название и код без GTIN", () => {
    const rows = markRows(
        [{
            organisationInn: "7701",
            productGroup: "water",
            name: "Вода питьевая",
            code: "sgtin-1",
            expireDate: "2026-03-10T00:00:00Z"
        }],
        organizations);

    assert.equal(rows.length, 1);
    assert.equal(rows[0].name, "Вода питьевая");
    assert.equal(rows[0].code, "sgtin-1");
    assert.equal(rows[0].expireDate, dateOnly("2026-03-10T00:00:00Z"));
    assert.equal(Object.hasOwn(rows[0], "gtin"), false);
});
