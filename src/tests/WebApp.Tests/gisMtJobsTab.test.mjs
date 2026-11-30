import test from "node:test";
import assert from "node:assert/strict";
import { jobRow } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtJobsTab.js";

const AT = "2026-11-27T05:47:00+00:00";
const NEXT = "2026-11-27T06:50:00+00:00";

test("выполняющаяся задача показывает, что делает, и подсвечена", () => {
    const row = jobRow({
        inn: "246109570307",
        kind: "writeOff",
        title: "Списание",
        phase: "Running",
        isRunning: true,
        state: "Выполняется с 12:47: отправлено актов 1 из 2.",
        at: AT,
        nextAt: NEXT
    });

    assert.match(row.state, /gismt-job-running/);
    assert.match(row.state, /Выполняется с 12:47: отправлено актов 1 из 2\./);
    assert.equal(row.id, "246109570307-writeOff");
});

test("ошибка в состоянии остаётся текстом, а не разметкой", () => {
    const row = jobRow({
        inn: "246109570307",
        kind: "stock",
        title: "Остатки",
        phase: "Failed",
        isRunning: false,
        state: "Ошибка: <нет связи>.",
        error: "<нет связи>"
    });

    assert.match(row.state, /gismt-job-failed/);
    assert.match(row.state, /&lt;нет связи&gt;/);
    assert.doesNotMatch(row.state, /<нет связи>/);
});

test("ожидание токена и успех различаются классом строки", () => {
    const waiting = jobRow({
        inn: "1",
        kind: "documents",
        title: "УПД",
        phase: "NoToken",
        state: "Ожидает токен True API."
    });

    const success = jobRow({
        inn: "1",
        kind: "documents",
        title: "УПД",
        phase: "Success",
        state: "Успешно: документов 3, марок 40."
    });

    assert.match(waiting.state, /gismt-job-notoken/);
    assert.match(success.state, /gismt-job-success/);
});

test("строка без состояния сервера не остаётся пустой", () => {
    const row = jobRow({ inn: "1", kind: "productGroups", title: "Товарные группы" });

    assert.match(row.state, /Успешно/);
    assert.match(row.state, /gismt-job/);
});
