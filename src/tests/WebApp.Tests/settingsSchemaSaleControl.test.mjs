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
                isEnabled: () => true,
                config: { click: config.click }
            });
        } else if (config.view === "datatable") {
            views.set(config.id, datatable(config.data || []));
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

function datatable(data) {
    return {
        data: {
            each(callback) {
                for (const row of data)
                    callback(row);
            }
        },
        filter() {},
        clearAll() {},
        parse() {},
        add() {},
        remove() {},
        getSelectedId() {
            return null;
        },
        getLastId() {
            return data.at(-1)?.id;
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

test("во вкладках схемы есть «Контроль продаж»", async () => {
    await view.showDialog({ id: "s1", name: "Магазины" });

    const tab = tabByHeader("Контроль продаж");
    assert.ok(tab);

    const ean = findField(tab, view.NAMES.checkMarkingRequiredByEan)[0];
    const recheck = findField(tab, view.NAMES.recheckRequestedMarksEnabled)[0];
    const time = findField(tab, view.NAMES.recheckRequestedMarksTime)[0];

    assert.equal(ean.label, "Проверять обязательность маркировки по EAN");
    assert.equal(recheck.label, "Повторно проверять статус марок, запрошенных за последние 24 часа");
    assert.equal(time.label, "Время проверки");
    assert.equal(ean.value, true);
    assert.equal(recheck.value, false);
    assert.equal(time.disabled, true);

    const row = tab.body.rows.find((item) => Array.isArray(item.cols)
        && item.cols.some((cell) => cell.id === view.NAMES.recheckRequestedMarksEnabled)
        && item.cols.some((cell) => cell.id === view.NAMES.recheckRequestedMarksTime));
    assert.ok(row);
    assert.equal(row.cols.at(-1) && Object.keys(row.cols.at(-1)).length, 0);
    assert.equal(time.labelPosition, "left");
});

test("сохранённая схема подставляет контроль продаж", async () => {
    await view.showDialog({
        id: "s1",
        name: "Магазины",
        saleControl: {
            checkMarkingRequiredByEan: false,
            recheckRequestedMarksEnabled: true,
            recheckRequestedMarksTime: "11:30:00"
        }
    });

    const tab = tabByHeader("Контроль продаж");
    const ean = findField(tab, view.NAMES.checkMarkingRequiredByEan)[0];
    const recheck = findField(tab, view.NAMES.recheckRequestedMarksEnabled)[0];
    const time = findField(tab, view.NAMES.recheckRequestedMarksTime)[0];

    assert.equal(ean.value, false);
    assert.equal(recheck.value, true);
    assert.equal(time.disabled, false);
    assert.equal(time.value.getHours(), 11);
    assert.equal(time.value.getMinutes(), 30);
});

test("снятая повторная проверка выключает поле времени", async () => {
    await view.showDialog({
        id: "s1",
        name: "Магазины",
        saleControl: {
            recheckRequestedMarksEnabled: true,
            recheckRequestedMarksTime: "11:30:00"
        }
    });

    const tab = tabByHeader("Контроль продаж");
    const recheck = findField(tab, view.NAMES.recheckRequestedMarksEnabled)[0];
    recheck.on.onChange(0);

    assert.equal(views.get(view.NAMES.recheckRequestedMarksTime).enabled, false);

    recheck.on.onChange(1);
    assert.equal(views.get(view.NAMES.recheckRequestedMarksTime).enabled, true);
});

test("сохранение пишет контроль продаж в схему", async () => {
    savedPayload = null;
    await view.showDialog({
        id: "s1",
        name: "Магазины",
        saleControl: {
            checkMarkingRequiredByEan: false,
            recheckRequestedMarksEnabled: true,
            recheckRequestedMarksTime: "11:30:00"
        }
    });

    views.get(view.NAMES.name).setValue("Магазины");
    views.get(view.NAMES.checkMarkingRequiredByEan).setValue(0);
    views.get(view.NAMES.recheckRequestedMarksEnabled).setValue(1);
    views.get(view.NAMES.recheckRequestedMarksTime).setValue(new Date(2000, 0, 1, 11, 30, 0));

    await view._send();

    assert.equal(savedPayload.saleControl.checkMarkingRequiredByEan, false);
    assert.equal(savedPayload.saleControl.recheckRequestedMarksEnabled, true);
    assert.equal(savedPayload.saleControl.recheckRequestedMarksTime, "11:30:00");
});
