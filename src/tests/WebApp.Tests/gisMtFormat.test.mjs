import { test } from "node:test";
import assert from "node:assert/strict";
import { dateOnly, dateTime } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtFormat.js";

test("ISO-строка показывается датой и временем", () => {
    assert.equal(dateTime("2026-11-18T10:05:00"), "18.11.2026 10:05");
    assert.equal(dateOnly("2026-11-18T10:05:00"), "18.11.2026");
});

test("unix-секунды из журнала показываются датой", () => {
    const seconds = Math.floor(new Date(2026, 10, 18, 12, 30, 0).getTime() / 1000);

    assert.equal(dateTime(seconds), "18.11.2026 12:30");
});

test("пустое и неразобранное значение дают пустую строку, а не NaN", () => {
    assert.equal(dateTime(null), "");
    assert.equal(dateTime(""), "");
    assert.equal(dateTime("not-a-date"), "");
    assert.equal(dateOnly(undefined), "");
});
