import test from "node:test";
import assert from "node:assert/strict";

const hotkeys = new Map();
const views = new Map();
const messages = [];
let lastWindow = null;

globalThis.webix = {
    html: { addStyle() {} },
    message(text) {
        messages.push(text);
    },
    template: { escape: (value) => String(value) },
    UIManager: {
        addHotKey(key, handler) {
            if (!hotkeys.has(key))
                hotkeys.set(key, []);
            hotkeys.get(key).push(handler);
        },
        removeHotKey(key, handler) {
            const handlers = hotkeys.get(key);
            if (!handlers)
                return;
            const rest = handlers.filter((item) => item !== handler);
            if (rest.length)
                hotkeys.set(key, rest);
            else
                hotkeys.delete(key);
        }
    },
    ui(config) {
        lastWindow = config;
        register(config);
        return { show() {} };
    }
};
globalThis.$$ = (id) => views.get(id) ?? null;

const view = (await import(
    "../../Presentation/WebApp/WebApp/wwwroot/js/modules/settingsSchema/settingsSchemaElementView.js"
)).default;

function register(config) {
    if (!config || typeof config !== "object")
        return;

    if (config.view === "window" && config.id) {
        views.set(config.id, {
            isVisible: () => true,
            close() {
                this.open = false;
            },
            destructor() {},
            open: true
        });
    }

    if (config.view === "button" && config.id) {
        views.set(config.id, {
            isEnabled: () => true,
            config: { click: config.click }
        });
    }

    if (config.view === "datatable" && config.id) {
        const data = config.data || [];
        views.set(config.id, {
            data,
            selected: data[0] ? [data[0].id] : [],
            getFirstId() {
                return data[0]?.id;
            },
            select(id) {
                this.selected = [id];
            },
            getSelectedId() {
                return this.selected;
            },
            getItem: (id) => data.find((row) => row.id === id)
        });
    }

    for (const value of Object.values(config)) {
        if (Array.isArray(value))
            value.forEach(register);
        else if (value && typeof value === "object")
            register(value);
    }
}

function mappingTable(rows) {
    return {
        rows,
        added: [],
        data: {
            each(callback) {
                for (const row of rows)
                    callback(row);
            }
        },
        add(row) {
            this.added.push(row);
            this.rows.push(row);
        },
        select() {},
        showItem() {}
    };
}

function prepare(presentAtolCodes) {
    hotkeys.clear();
    views.clear();
    messages.length = 0;
    lastWindow = null;
    view._hotkeys = null;

    const defaults = [
        { atolCode: 13, trueApiGroupId: 8, name: "Молоко", checkSmp: false },
        { atolCode: 43, trueApiGroupId: 28, name: "Радиоэлектроника", checkExpireDate: true }
    ];
    view.defaults = { gisMtProductMappings: defaults };

    const rows = presentAtolCodes.map((atolCode) => {
        const source = defaults.find((row) => row.atolCode === atolCode);
        return { id: atolCode, ...source };
    });
    views.set(view.NAMES.mappingTable, mappingTable(rows));
    views.set(view.NAMES.windowId, {
        isVisible: () => true,
        close() {}
    });
    views.set(view.NAMES.cancelButton, {
        isEnabled: () => true,
        config: { click() { this.clicks = (this.clicks || 0) + 1; } }
    });
    views.set(view.NAMES.onlyWithSettings, { getValue: () => 0, setValue() {} });
}

function press(key) {
    for (const handler of [...(hotkeys.get(key) || [])])
        handler();
}

test("если все группы уже в схеме, подбор не открывается", () => {
    prepare([13, 43]);

    view._addMapping();

    assert.deepEqual(messages, [view.LABELS.nothingToAdd]);
    assert.equal(lastWindow, null);
});

test("подбор показывает только группы, которых нет в схеме", () => {
    prepare([13]);

    view._addMapping();

    const table = lastWindow.body.rows[0];
    assert.equal(lastWindow.head, view.LABELS.pickTitle);
    assert.deepEqual(table.data.map((row) => row.atolCode), [43]);
    assert.equal(table.data[0].trueApiGroupId, 28);
    assert.equal(table.data[0].name, "Радиоэлектроника");
});

test("выбранная группа переносится в схему вместе с флажками", () => {
    prepare([13]);
    view._addMapping();

    view._confirmGroupPick();

    const mapping = views.get(view.NAMES.mappingTable);
    assert.equal(mapping.added.length, 1);
    assert.equal(mapping.added[0].atolCode, 43);
    assert.equal(mapping.added[0].trueApiGroupId, 28);
    assert.equal(mapping.added[0].checkExpireDate, true);
    assert.equal(views.get(view.NAMES.pickWindow).open, false);
});

test("Esc в подборе закрывает подбор и не закрывает схему", () => {
    prepare([13]);
    view._setHotkeys(view._schemaHotkeys());
    view._addMapping();

    press("esc");

    assert.equal(views.get(view.NAMES.pickWindow).open, false);
    assert.equal(views.get(view.NAMES.cancelButton).config.clicks, undefined);
});
