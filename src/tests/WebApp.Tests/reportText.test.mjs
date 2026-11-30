import test from "node:test";
import assert from "node:assert/strict";
import { listReportHeader, reportPreamble, reportStamp } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/reports/reportText.js";

test("шапка списка содержит имя, дату, отбор и страницу", () => {
    assert.deepEqual(
        listReportHeader("Список инстансов", "30.11.2026 16:40", "", 2, 50, 120),
        [
            ["Отчет", "Список инстансов"],
            ["Дата формирования", "30.11.2026 16:40"],
            ["Отбор", "нет"],
            ["Страница", "2, 50 из 120"]
        ]);

    const filtered = listReportHeader(
        "Статистика проверок",
        "30.11.2026 16:40",
        "Установлены фильтры: период = Сегодня",
        1,
        3,
        3);

    assert.equal(filtered[2][1], "Установлены фильтры: период = Сегодня");
    assert.deepEqual(filtered[3], ["Страница", "1, 3 из 3"]);
});

test("преамбула печати собирается из строк шапки", () => {
    assert.equal(
        reportPreamble([
            ["Отчет", "Список инстансов"],
            ["Дата формирования", "30.11.2026 16:40"],
            ["Отбор", "нет"],
            ["Страница", "1, 2 из 2"]
        ]),
        [
            "Отчет: Список инстансов",
            "Дата формирования: 30.11.2026 16:40",
            "Отбор: нет",
            "Страница: 1, 2 из 2"
        ].join("\n"));
});

test("дата отчёта — текст без разметки, пустая дата не пишется", () => {
    const updated = new Date(2026, 10, 30, 16, 5);
    assert.equal(reportStamp(updated), "30.11.26 16:05");
    assert.equal(reportStamp(""), "");
    assert.equal(reportStamp("не дата"), "");

    const unset = new Date(2026, 0, 1);
    unset.setFullYear(1);
    assert.equal(reportStamp(unset), "");
});
