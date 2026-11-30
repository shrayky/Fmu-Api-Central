import { test } from "node:test";
import assert from "node:assert/strict";
import { formatGisMtStatus } from "../../Presentation/WebApp/WebApp/wwwroot/js/utils/formatGisMtStatus.js";

const empty = "—";

test("без кода показывает прочерк", () => {
    assert.equal(formatGisMtStatus({}, empty), empty);
    assert.equal(formatGisMtStatus({ gisMtLastStatus: {} }, empty), empty);
});

test("успешный код показывает только код", () => {
    const html = formatGisMtStatus({
        trueApiEnabled: true,
        gisMtLastStatus: { code: 200, description: "OK" }
    }, empty);

    assert.match(html, />200</);
    assert.doesNotMatch(html, /E74C3C/);
});

test("ошибка ЧЗ показывает код, а описание уходит в подсказку", () => {
    const html = formatGisMtStatus({
        trueApiEnabled: true,
        gisMtLastStatus: { code: 401, description: "Unauthorized" }
    }, empty);

    assert.match(html, />401</);
    assert.doesNotMatch(html, />401 Unauthorized</);
    assert.match(html, /title="Unauthorized"/);
    assert.match(html, /E74C3C/);
});

// Круг пишет сбой прохода кодом 0 и текстом в описании: «нет открытых групп», отказ Честного знака.
test("код 0 без ответа ЧЗ показывает 0 и текст в подсказке", () => {
    const html = formatGisMtStatus({
        trueApiEnabled: true,
        gisMtLastStatus: { code: 0, description: "Нет открытых товарных групп" }
    }, empty);

    assert.match(html, />0</);
    assert.match(html, /title="Нет открытых товарных групп"/);
    assert.match(html, /E74C3C/);
});

test("код 0 с отказом HTTP показывает код ответа из описания", () => {
    const description = "/api/v4/true-api/cises/aggregated/list вернул 500";
    const html = formatGisMtStatus({
        trueApiEnabled: true,
        gisMtLastStatus: { code: 0, description }
    }, empty);

    assert.match(html, />500</);
    assert.match(html, /title="\/api\/v4\/true-api\/cises\/aggregated\/list вернул 500"/);
    assert.match(html, /E74C3C/);
});

test("код ответа берётся и из текста авторизации", () => {
    const html = formatGisMtStatus({
        trueApiEnabled: true,
        gisMtLastStatus: { code: 0, description: "/api/v3/true-api/auth/signed-in вернул код ошибки 401" }
    }, empty);

    assert.match(html, />401</);
});

test("сбой разбора ответа 200 остаётся ошибкой в колонке", () => {
    const html = formatGisMtStatus({
        trueApiEnabled: true,
        gisMtLastStatus: { code: 0, description: "/api/v4/true-api/doc/list вернул 200 без JSON" }
    }, empty);

    assert.match(html, />200</);
    assert.match(html, /E74C3C/);
    assert.match(html, /title="\/api\/v4\/true-api\/doc\/list вернул 200 без JSON"/);
});

test("код 0 без описания — пустой статус, прочерк", () => {
    assert.equal(formatGisMtStatus({
        trueApiEnabled: true,
        gisMtLastStatus: { code: 0, description: "" }
    }, empty), empty);
});

test("интеграция выключена — прочерк вместо ошибки", () => {
    assert.equal(formatGisMtStatus({
        trueApiEnabled: false,
        gisMtLastStatus: { code: 401, description: "Unauthorized" }
    }, empty), empty);
});

test("экранирует HTML и кавычки в подсказке", () => {
    const html = formatGisMtStatus({
        trueApiEnabled: true,
        gisMtLastStatus: { code: 500, description: `<b>fail</b> "x"` }
    }, empty);

    assert.match(html, /title="&lt;b&gt;fail&lt;\/b&gt; &quot;x&quot;"/);
    assert.doesNotMatch(html, /<b>/);
});
