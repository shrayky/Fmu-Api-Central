import test from "node:test";
import assert from "node:assert/strict";
import userElementView from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/users/userElementView.js";
import { visibilityHint, visibilityTabs } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/users/userVisibility.js";

const NAMES = userElementView.NAMES;

test("видимость пользователя разложена на вкладки слева", () => {
    const { body } = visibilityTabs(userElementView, {});

    const strip = findById(body, NAMES.visibilityTabs);
    assert.equal(strip.view, "sidebar");
    assert.deepEqual(strip.data, [
        { id: "organizations", value: "Видимость организаций" },
        { id: "groups", value: "Видимость групп инстансов" }
    ]);

    const panels = findById(body, NAMES.visibilityPanels);
    assert.equal(panels.view, "multiview");
    assert.deepEqual(panels.cells.map((cell) => cell.id), ["organizations", "groups"]);
});

test("на каждой вкладке своя таблица и кнопки добавления и удаления", () => {
    const { body } = visibilityTabs(userElementView, {});

    const panels = findById(body, NAMES.visibilityPanels);
    const organizations = panels.cells[0];
    const groups = panels.cells[1];

    assert.equal(findById(organizations, NAMES.organizations).view, "datatable");
    assert.equal(findById(groups, NAMES.groups).view, "datatable");

    for (const pane of [organizations, groups]) {
        const buttons = collect(pane, (element) => element.view === "button")
            .map((element) => element.value);
        assert.deepEqual(buttons, ["Добавить", "Удалить"]);
    }
});

test("вкладки переключаются без анимации", () => {
    const { body } = visibilityTabs(userElementView, {});

    const panels = findById(body, NAMES.visibilityPanels);
    assert.equal(panels.animate, false);
});

test("подсказка стоит под таблицей своей вкладки", () => {    const { body } = visibilityTabs(userElementView, {});
    const panels = findById(body, NAMES.visibilityPanels);

    const rows = panels.cells[0].rows;
    assert.equal(rows[1].id, NAMES.organizations);
    assert.equal(rows[2].id, NAMES.organizationsHint);

    // Место под подсказку занято всегда, иначе показ текста перекраивает окно.
    assert.ok(rows[2].height >= 24);
});

test("пустая таблица организаций показывает, что видны все", () => {
    const { body } = visibilityTabs(userElementView, { organizationIds: [] });

    const hint = findById(body, NAMES.organizationsHint);
    assert.equal(hint.view, "template");
    assert.equal(hint.template, "Видны все организации");
});

test("заполненная таблица организаций убирает подсказку", () => {
    const { body } = visibilityTabs(userElementView, { organizationIds: ["org-1"] });

    const table = findById(body, NAMES.organizations);
    assert.deepEqual(table.data, [{ id: "org-1", name: "org-1" }]);

    assert.equal(findById(body, NAMES.organizationsHint).template, "");
});

test("пустая таблица групп инстансов показывает, что видны все", () => {
    const { body } = visibilityTabs(userElementView, { instanceGroupIds: [] });

    assert.equal(findById(body, NAMES.groupsHint).template, "Видны все группы инстансов");
});

test("заполненная таблица групп инстансов убирает подсказку", () => {
    const { body } = visibilityTabs(userElementView, { instanceGroupIds: ["group-1"] });

    assert.equal(findById(body, NAMES.groupsHint).template, "");
});

test("подсказку видят только у пустой таблицы", () => {
    const tab = { emptyHint: "Видны все" };

    assert.equal(visibilityHint(tab, 0), "Видны все");
    assert.equal(visibilityHint(tab, 2), "");
});

test("подсказка включается и выключается по числу строк таблицы", () => {
    const calls = [];
    const table = { count: () => 0 };
    const hint = {
        define: (key, value) => calls.push([key, value]),
        refresh: () => {}
    };

    globalThis.$$ = (id) => {
        if (id === NAMES.organizations)
            return table;
        if (id === NAMES.organizationsHint)
            return hint;
        return null;
    };

    const tab = {
        tableId: NAMES.organizations,
        hintId: NAMES.organizationsHint,
        emptyHint: "Видны все организации"
    };

    userElementView._syncVisibilityHint(tab);
    assert.deepEqual(calls, [["template", "Видны все организации"]]);

    calls.length = 0;
    table.count = () => 1;
    userElementView._syncVisibilityHint(tab);
    assert.deepEqual(calls, [["template", ""]]);

    delete globalThis.$$;
});

function findById(config, id) {
    return collect(config, (element) => element.id === id)[0] ?? null;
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
