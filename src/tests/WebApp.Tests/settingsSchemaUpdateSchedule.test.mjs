import test from "node:test";
import assert from "node:assert/strict";

const hotkeys = new Map();
const views = new Map();
const messages = [];
let lastWindow = null;
let savedPayload = null;

globalThis.localStorage = {
    store: {
        jwtToken: "token",
        tokenExpiresAt: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
        serverUrl: "http://central.test"
    },
    getItem(key) {
        return this.store[key] ?? null;
    },
    setItem(key, value) {
        this.store[key] = String(value);
    },
    removeItem(key) {
        delete this.store[key];
    }
};

globalThis.window = { location: { origin: "http://central.test" } };

globalThis.fetch = async (url, options = {}) => {
    if (String(url).includes("/defaults")) {
        return jsonResponse({
            httpRequestTimeouts: {
                cdnRequestTimeout: 15,
                checkMarkRequestTimeout: 2,
                checkInternetConnectionTimeout: 15,
                syncWithTsPiot: true
            },
            gisMtProductMappings: [],
            hostsToPing: [],
            saleControl: {
                checkMarkingRequiredByEan: true,
                recheckRequestedMarksEnabled: false,
                recheckRequestedMarksTime: "10:00:00"
            },
            updateSchedule: {
                individualSchedule: false,
                schedulerUpdateDownload: []
            }
        });
    }

    if (options.method === "POST") {
        savedPayload = JSON.parse(options.body);
        return jsonResponse({});
    }

    return jsonResponse({});
};

globalThis.webix = {
    html: { addStyle() {} },
    uid: () => 1,
    message(text) {
        messages.push(text);
    },
    template: { escape: (value) => String(value) },
    extend() {},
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

function jsonResponse(value) {
    return {
        ok: true,
        status: 200,
        json: async () => value,
        text: async () => JSON.stringify(value)
    };
}

function register(config) {
    if (!config || typeof config !== "object")
        return;

    if (config.id) {
        if (config.view === "window") {
            views.set(config.id, {
                isVisible: () => true,
                close() {
                    this.open = false;
                },
                destructor() {},
                open: true
            });
        } else if (config.view === "button") {
            views.set(config.id, {
                enabled: config.disabled !== true,
                isEnabled() {
                    return this.enabled;
                },
                enable() {
                    this.enabled = true;
                },
                disable() {
                    this.enabled = false;
                },
                config: { click: config.click }
            });
        } else if (config.view === "datatable" || config.view === "formtable") {
            views.set(config.id, datatable(config.data || [], config.disabled === true));
        } else {
            views.set(config.id, field(config));
        }
    }

    for (const value of Object.values(config)) {
        if (Array.isArray(value))
            value.forEach(register);
        else if (value && typeof value === "object")
            register(value);
    }
}

function field(config) {
    return {
        value: config.value,
        enabled: config.disabled !== true,
        getValue() {
            return this.value;
        },
        setValue(value) {
            this.value = value;
        },
        enable() {
            this.enabled = true;
        },
        disable() {
            this.enabled = false;
        },
        focus() {},
        showProgress() {},
        hideProgress() {},
        config
    };
}

function datatable(data, disabled) {
    const rows = data.map((row) => ({ ...row }));
    return {
        rows,
        enabled: !disabled,
        data: {
            each(callback) {
                for (const row of rows)
                    callback(row);
            }
        },
        serialize() {
            return rows.map((row) => ({ ...row }));
        },
        filter() {},
        clearAll() {
            rows.length = 0;
        },
        parse() {},
        add() {},
        remove() {},
        count() {
            return rows.length;
        },
        getSelectedId() {
            return null;
        },
        getLastId() {
            return rows.at(-1)?.id;
        },
        enable() {
            this.enabled = true;
        },
        disable() {
            this.enabled = false;
        },
        isEnabled() {
            return this.enabled;
        }
    };
}

function tabByHeader(header) {
    const form = lastWindow.body;
    const tabs = form.elements.find((item) => item.view === "tabview");
    return tabs.cells.find((cell) => cell.header === header);
}

function findField(node, id, found = []) {
    if (!node || typeof node !== "object")
        return found;

    if (node.id === id)
        found.push(node);

    for (const value of Object.values(node)) {
        if (Array.isArray(value))
            value.forEach((item) => findField(item, id, found));
        else if (value && typeof value === "object")
            findField(value, id, found);
    }

    return found;
}

test("во вкладках схемы есть «Расписание обновления»", async () => {
    await view.showDialog({ id: "s1", name: "Магазины" });

    const tab = tabByHeader("Расписание обновления");
    assert.ok(tab);

    const flag = findField(tab, view.NAMES.individualSchedule)[0];
    const table = findField(tab, view.NAMES.scheduleTable)[0];

    assert.equal(flag.label, "Индивидуальное расписание");
    assert.equal(flag.value, false);
    assert.equal(table.columns[0].header, "Начало");
    assert.equal(table.columns[1].header, "Окончание");
    assert.equal(table.disabled, true);
});

test("сохранённая схема подставляет расписание обновлений", async () => {
    await view.showDialog({
        id: "s1",
        name: "Магазины",
        updateSchedule: {
            individualSchedule: true,
            schedulerUpdateDownload: [
                { id: 1, beginTime: "21:00:00", endTime: "23:59:00" },
                { id: 2, beginTime: "00:00:00", endTime: "07:00:00" }
            ]
        }
    });

    const tab = tabByHeader("Расписание обновления");
    const flag = findField(tab, view.NAMES.individualSchedule)[0];
    const table = findField(tab, view.NAMES.scheduleTable)[0];

    assert.equal(flag.value, true);
    assert.equal(table.disabled, false);
    assert.equal(table.data.length, 2);
    assert.equal(table.data[0].beginTime, "21:00:00");
    assert.equal(table.data[0].endTime, "23:59:00");
    assert.equal(table.data[1].beginTime, "00:00:00");
    assert.equal(table.data[1].endTime, "07:00:00");
});

test("снятое индивидуальное расписание выключает таблицу", async () => {
    await view.showDialog({
        id: "s1",
        name: "Магазины",
        updateSchedule: {
            individualSchedule: true,
            schedulerUpdateDownload: [
                { id: 1, beginTime: "21:00:00", endTime: "23:59:00" }
            ]
        }
    });

    const tab = tabByHeader("Расписание обновления");
    const flag = findField(tab, view.NAMES.individualSchedule)[0];
    flag.on.onChange(0);

    assert.equal(views.get(view.NAMES.scheduleTable).enabled, false);

    flag.on.onChange(1);
    assert.equal(views.get(view.NAMES.scheduleTable).enabled, true);
});

test("сохранение пишет расписание обновлений в схему", async () => {
    savedPayload = null;
    await view.showDialog({
        id: "s1",
        name: "Магазины",
        updateSchedule: {
            individualSchedule: true,
            schedulerUpdateDownload: [
                { id: 1, beginTime: "21:00:00", endTime: "23:59:00" }
            ]
        }
    });

    views.get(view.NAMES.name).setValue("Магазины");
    views.get(view.NAMES.individualSchedule).setValue(1);

    await view._send();

    assert.equal(savedPayload.updateSchedule.individualSchedule, true);
    assert.equal(savedPayload.updateSchedule.schedulerUpdateDownload.length, 1);
    assert.equal(savedPayload.updateSchedule.schedulerUpdateDownload[0].beginTime, "21:00:00");
    assert.equal(savedPayload.updateSchedule.schedulerUpdateDownload[0].endTime, "23:59:00");
});
