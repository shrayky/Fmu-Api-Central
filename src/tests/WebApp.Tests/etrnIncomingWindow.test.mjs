import { describe, test } from "node:test";
import assert from "node:assert/strict";

const views = new Map();
const messages = [];

globalThis.$$ = (id) => views.get(id) ?? null;
globalThis.webix = {
    message: (options) => messages.push(typeof options === "string" ? { text: options } : options),
    template: {
        escape: (value) => String(value ?? "")
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
    },
    UIManager: {
        addHotKey() {},
        removeHotKey() {}
    },
    ui(config, parent, replacement) {
        if (replacement || parent?.getNode) {
            indexView(config);
            return { config };
        }

        const dialog = createDialog(config);
        if (config.id)
            views.set(config.id, dialog);
        indexChildren(config);
        return dialog;
    }
};
globalThis.window = {
    innerWidth: 1200,
    innerHeight: 800,
    document: { createElement }
};
globalThis.document = globalThis.window.document;

const etrnService = (await import("../../Presentation/WebApp/WebApp/wwwroot/js/services/etrnService.js")).default;
const { openEtrnIncomingWindow } = await import("../../Presentation/WebApp/WebApp/wwwroot/js/modules/etrn/etrnIncomingWindow.js");

function createElement(tag) {
    return {
        tag,
        className: "",
        children: [],
        parent: null,
        _text: "",
        set textContent(value) {
            this._text = String(value ?? "");
        },
        get textContent() {
            return this._text;
        },
        set innerHTML(html) {
            this.children = parseFragment(html);
            for (const child of this.children)
                child.parent = this;
        },
        appendChild(child) {
            child.parent = this;
            this.children.push(child);
            return child;
        },
        remove() {
            if (!this.parent)
                return;

            this.parent.children = this.parent.children.filter((item) => item !== this);
            this.parent = null;
        },
        querySelector(selector) {
            const className = selector.startsWith(".") ? selector.slice(1) : "";
            const walk = (node) => {
                for (const child of node.children) {
                    if (child.className.split(/\s+/).includes(className))
                        return child;

                    const found = walk(child);
                    if (found)
                        return found;
                }

                return null;
            };
            return walk(this);
        }
    };
}

function parseFragment(html) {
    const roots = [];
    const stack = [{ children: roots }];
    const pattern = /<\/([a-z0-9]+)>|<([a-z0-9]+)([^>]*)>/gi;
    for (const match of html.matchAll(pattern)) {
        if (match[1]) {
            stack.pop();
            continue;
        }

        const node = createElement(match[2]);
        const classMatch = /class=['"]([^'"]+)['"]/.exec(match[3] || "");
        if (classMatch)
            node.className = classMatch[1];

        const parent = stack[stack.length - 1];
        parent.children.push(node);
        node.parent = parent.node ?? null;
        stack.push({ children: node.children, node });
    }

    return roots;
}

function createDialog(config) {
    const node = createElement("div");
    return {
        config,
        disabled: false,
        $destructed: false,
        node,
        _handlers: {},
        getNode() {
            return node;
        },
        getBody() {
            return { config: config.body };
        },
        getHead() {
            return {
                queryView(query) {
                    const found = (config.head?.elements || []).find((item) => item.view === query.view);
                    if (!found)
                        return null;

                    return {
                        setValue(value) {
                            found.label = value;
                        }
                    };
                }
            };
        },
        show() {},
        disable() {
            this.disabled = true;
        },
        enable() {
            this.disabled = false;
        },
        close() {
            this.destructor();
        },
        destructor() {
            this.$destructed = true;
            if (config.id && views.get(config.id) === this)
                views.delete(config.id);
            for (const handler of this._handlers.onDestruct || [])
                handler();
        },
        attachEvent(name, handler) {
            (this._handlers[name] ||= []).push(handler);
        }
    };
}

function indexChildren(config) {
    for (const list of [config?.rows, config?.cols, config?.elements]) {
        if (Array.isArray(list))
            list.forEach(indexView);
    }

    if (config?.body)
        indexView(config.body);
}

function indexView(config) {
    if (!config || typeof config !== "object")
        return;

    if (config.id)
        views.set(config.id, viewOf(config));
    indexChildren(config);
}

function viewOf(config) {
    return {
        config,
        define(name, value) {
            this.config[name] = value;
        },
        refresh() {},
        disable() {},
        hide() {},
        show() {},
        setValue(value) {
            this.config.value = value;
        },
        getValue() {
            return this.config.value ?? "";
        },
        destructor() {
            if (config.id)
                views.delete(config.id);
        }
    };
}

function deferred() {
    let resolve;
    let reject;
    const promise = new Promise((ok, fail) => {
        resolve = ok;
        reject = fail;
    });
    return { promise, resolve, reject };
}

function stageText(dialog) {
    return dialog?.getNode()?.querySelector(".vetis-quench-text")?.textContent ?? null;
}

function windowTitle(dialog) {
    return dialog.config.head.elements.find((item) => item.view === "label").label;
}

function closeWindow(dialog) {
    dialog.config.head.elements.find((item) => item.icon === "wxi-close").click();
}

function loadedDocument(id, number, salePointUid = "sp-1") {
    return {
        id,
        number,
        date: "2026-12-01",
        organizationName: "Орг",
        operatorName: "Saby",
        consignor: "Поставщик",
        deliveryAddress: "Адрес",
        uid: "uid-1",
        status: "Waiting",
        statusLabel: "Ждёт приёмки",
        lastError: "",
        salePointUid,
        salePointName: "Точка",
        canDecide: true,
        canCorrect: false,
        generalComment: "",
        lines: [],
        salePoints: []
    };
}

describe("открытие документа ЭТрН", { concurrency: false }, () => {
    test("пока документ читается, окно уже открыто с заглушкой и не закрывается", async () => {
        views.clear();
        messages.length = 0;
        const document = deferred();
        const match = deferred();
        etrnService.incomingDocument = () => document.promise;
        etrnService.matchSalePoint = () => match.promise;

        const opening = openEtrnIncomingWindow({ id: "doc-1", number: "черновик", date: "2026-12-01" });
        const dialog = $$("etrnIncomingWindow");

        assert.ok(dialog);
        assert.equal(windowTitle(dialog), "Документ № черновик от 01.12.2026");
        assert.equal(stageText(dialog), "Загрузка документа");
        assert.equal(dialog.disabled, true);
        closeWindow(dialog);
        assert.equal($$("etrnIncomingWindow"), dialog);

        document.resolve(loadedDocument("doc-1", "ТН-1", ""));
        await Promise.resolve();
        assert.equal(stageText(dialog), "Загрузка документа");
        assert.equal($$("etrnIncomingInfo"), null);

        match.resolve(loadedDocument("doc-1", "ТН-1"));
        await opening;

        assert.equal(stageText(dialog), null);
        assert.equal(dialog.disabled, false);
        assert.equal(windowTitle(dialog), "Документ № ТН-1 от 01.12.2026");
        assert.match($$("etrnIncomingInfo").config.template, /ТН-1/);
        closeWindow(dialog);
        assert.equal($$("etrnIncomingWindow"), null);
    });

    test("ошибка чтения закрывает окно и показывает сообщение", async () => {
        views.clear();
        messages.length = 0;
        etrnService.incomingDocument = async () => {
            throw new Error("Документ не найден.");
        };

        await openEtrnIncomingWindow({ id: "doc-1", number: "ТН-1", date: "2026-12-01" });

        assert.equal($$("etrnIncomingWindow"), null);
        assert.deepEqual(messages.at(-1), { text: "Документ не найден.", type: "error" });
    });

    test("ответ предыдущего открытия не заполняет уже другое окно", async () => {
        views.clear();
        messages.length = 0;
        const first = deferred();
        const second = deferred();
        etrnService.incomingDocument = (id) => id === "a" ? first.promise : second.promise;
        etrnService.matchSalePoint = async () => {
            throw new Error("подбор не нужен");
        };

        const openFirst = openEtrnIncomingWindow({ id: "a", number: "А", date: "2026-12-01" });
        const openSecond = openEtrnIncomingWindow({ id: "b", number: "Б", date: "2026-12-02" });

        first.resolve(loadedDocument("a", "А-номер"));
        await openFirst;

        const dialog = $$("etrnIncomingWindow");
        assert.equal(windowTitle(dialog), "Документ № Б от 02.12.2026");
        assert.equal(stageText(dialog), "Загрузка документа");
        assert.equal(dialog.disabled, true);
        assert.equal($$("etrnIncomingInfo"), null);

        second.resolve(loadedDocument("b", "Б-номер"));
        await openSecond;

        assert.match($$("etrnIncomingInfo").config.template, /Б-номер/);
        assert.doesNotMatch($$("etrnIncomingInfo").config.template, /А-номер/);
    });

    test("ошибка предыдущего открытия не закрывает уже другое окно", async () => {
        views.clear();
        messages.length = 0;
        const first = deferred();
        const second = deferred();
        etrnService.incomingDocument = (id) => id === "a" ? first.promise : second.promise;

        const openFirst = openEtrnIncomingWindow({ id: "a", number: "А", date: "2026-12-01" });
        const openSecond = openEtrnIncomingWindow({ id: "b", number: "Б", date: "2026-12-02" });
        messages.length = 0;

        first.reject(new Error("сбой"));
        await openFirst;

        const dialog = $$("etrnIncomingWindow");
        assert.equal(windowTitle(dialog), "Документ № Б от 02.12.2026");
        assert.equal(stageText(dialog), "Загрузка документа");
        assert.equal(messages.length, 0);

        second.resolve(loadedDocument("b", "Б-номер"));
        await openSecond;
    });
});
