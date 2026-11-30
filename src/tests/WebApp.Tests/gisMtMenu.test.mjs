import { test } from "node:test";
import assert from "node:assert/strict";
import { MENU_ITEMS } from "../../Presentation/WebApp/WebApp/wwwroot/js/config/menu.js";
import { visibleMenuItems } from "../../Presentation/WebApp/WebApp/wwwroot/js/config/menuAvailability.js";

const ids = (items) => items.map((item) => item.id);

test("без включённого True API пункта ГИС МТ нет", () => {
    assert.ok(!ids(visibleMenuItems(MENU_ITEMS, false, false, false)).includes("gisMtSettings"));
});

test("при включённом True API пункт ГИС МТ виден и открывает раздел", () => {
    const shown = visibleMenuItems(MENU_ITEMS, false, false, true);

    assert.ok(ids(shown).includes("gisMtSettings"));
    const item = shown.find((entry) => entry.id === "gisMtSettings");
    assert.equal(item.value, "ГИС МТ");
});

test("пункт ГИС МТ стоит выше Ветиса", () => {
    const shown = ids(visibleMenuItems(MENU_ITEMS, true, true, true));

    assert.ok(shown.indexOf("gisMtSettings") < shown.indexOf("vetis"));
});

test("пункт ГИС МТ не зависит от Ветис и ЭТрН", () => {
    assert.ok(ids(visibleMenuItems(MENU_ITEMS, false, false, true)).includes("gisMtSettings"));
    assert.ok(!ids(visibleMenuItems(MENU_ITEMS, true, true, false)).includes("gisMtSettings"));
});
