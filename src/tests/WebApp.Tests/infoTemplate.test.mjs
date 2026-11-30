import test from "node:test";
import assert from "node:assert/strict";
import { infoTemplate } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/vetis/vetisWindow.js";

globalThis.webix = {
    template: {
        escape: (value) => String(value ?? "")
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
    }
};

test("правая часть строки шапки прижимается к краю", () => {
    const template = infoTemplate([["Организация", "Большаков С.А.", "ИНН 246109570307"]], 200).template;

    assert.match(template, /display:flex/);
    assert.match(template, /justify-content:space-between/);
    assert.match(template, /Большаков С\.А\./);
    assert.match(template, /ИНН 246109570307/);
});

test("строка без правой части остаётся простой", () => {
    const template = infoTemplate([["Номер", "ON_1"]], 200).template;

    assert.equal(template, "<div><b>Номер:</b> ON_1</div>");
});

test("пустые значения строк шапки скрываются", () => {
    assert.equal(infoTemplate([["Поставщик", ""], ["Номер", "ON_1"]], 200).template, "<div><b>Номер:</b> ON_1</div>");
});
