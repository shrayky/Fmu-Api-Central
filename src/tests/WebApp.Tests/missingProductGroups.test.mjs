import { test } from "node:test";
import assert from "node:assert/strict";
import { missingProductGroups } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/settingsSchema/missingProductGroups.js";

test("в подбор попадают группы с кодом Атол и ЧЗ, которых ещё нет в схеме", () => {
    const defaults = [
        { atolCode: 44, trueApiGroupId: 51, name: "Ноутбуки" },
        { atolCode: 0, trueApiGroupId: 11, name: "Без кода Атол" },
        { atolCode: 13, trueApiGroupId: 8, name: "Молоко" },
        { atolCode: 43, trueApiGroupId: 0, name: "Без кода ЧЗ" },
        { atolCode: 15, trueApiGroupId: 13, name: "Вода" }
    ];

    const missing = missingProductGroups(defaults, [13]);

    assert.deepEqual(
        missing.map((row) => row.atolCode),
        [15, 44]
    );
});
