import test from "node:test";
import assert from "node:assert/strict";
import gisMtService from "../../Presentation/WebApp/WebApp/wwwroot/js/services/gisMtService.js";
import { documentsBody, fetchDocuments, loadDocuments } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtDocumentsTab.js";
import { ALL_FILTER_VALUE } from "../../Presentation/WebApp/WebApp/wwwroot/js/utils/organizationFilter.js";

/** Находит узел раскладки по признаку. */
function findNode(node, predicate) {
    if (!node || typeof node !== "object")
        return null;

    if (predicate(node))
        return node;

    for (const key of ["rows", "cols", "cells", "elements"]) {
        for (const child of node[key] ?? []) {
            const match = findNode(child, predicate);
            if (match)
                return match;
        }
    }

    return null;
}

function documentsView() {
    return {
        LABELS: {
            organization: "Организация",
            allOrganizations: "Все организации",
            documentKind: "Вид",
            documentNumber: "Номер",
            documentDate: "Дата",
            documentStatus: "Статус",
            gisMtStatus: "Статус ГИС МТ",
            documentMarks: "Кодов",
            productGroup: "Товарная группа",
            refresh: "Обновить",
            allStatuses: "Все статусы",
            awaitingGisStatus: "Ожидают статус ГИС МТ"
        },
        NAMES: {
            documentsInn: "gisMtDocumentsInn",
            documentsStatus: "gisMtDocumentsStatus"
        }
    };
}

test("вкладка документов шлёт курсор следующей страницы", async () => {
    const calls = [];
    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint) => {
            calls.push(endpoint);
            return Promise.resolve({
                result: true,
                value: {
                    rows: [{
                        id: "u49",
                        kind: "upd",
                        number: "u49",
                        date: "2026-11-17T09:00:00.000Z",
                        loadedAt: "2026-11-18T12:00:00.000Z",
                        status: "CHECKED_OK",
                        statusLabel: "CHECKED_OK",
                        marksCount: 1,
                        productGroup: "milk"
                    }],
                    hasMore: true
                }
            });
        }
    };

    const first = await fetchDocuments({ organizationInn: "1", status: "CHECKED_OK" }, "");
    const second = await fetchDocuments({ organizationInn: "1", status: "CHECKED_OK" }, first.bookmark);

    assert.equal(calls.length, 2);
    assert.doesNotMatch(calls[0], /before=/);
    assert.match(calls[1], /before=2026-11-18T12/);
    assert.match(calls[1], /beforeNumber=u49/);
    assert.equal(second.rows[0].kind, "УПД");
    assert.match(first.rows[0].date, /17\.11\.2026/);
    assert.equal(first.rows[0].productGroupName, "milk");
});

test("документ сохраняет организацию строки", async () => {
    gisMtService.authService = {
        makeAuthenticatedRequest: () => Promise.resolve({
            result: true,
            value: {
                rows: [{
                    id: "u51",
                    kind: "upd",
                    number: "u51",
                    date: "2026-11-19T09:00:00.000Z",
                    loadedAt: "2026-11-19T12:00:00.000Z",
                    status: "CHECKED_OK",
                    statusLabel: "CHECKED_OK",
                    marksCount: 1,
                    productGroup: "milk",
                    organisationInn: "246109570307"
                }],
                hasMore: false
            }
        })
    };

    const page = await fetchDocuments({}, "");

    assert.equal(page.rows[0].organisationInn, "246109570307");
});

test("у акта статус обработки в ГИС МТ идёт отдельным полем, локальный статус не подменяется", async () => {
    gisMtService.authService = {
        makeAuthenticatedRequest: () => Promise.resolve({
            result: true,
            value: {
                rows: [{
                    id: "r1",
                    kind: "receipt",
                    number: "r1",
                    date: "2026-11-25T16:55:00.000Z",
                    loadedAt: "2026-11-25T16:55:00.000Z",
                    status: "sent",
                    statusLabel: "Отправлен",
                    gisMtStatus: "CHECKED_NOT_OK",
                    gisMtStatusLabel: "Обработан с ошибками",
                    marksCount: 414,
                    productGroup: "water",
                    productGroupName: "Вода"
                }],
                hasMore: false
            }
        })
    };

    const page = await fetchDocuments({}, "");

    assert.equal(page.rows[0].status, "Отправлен");
    assert.equal(page.rows[0].gisMtStatus, "Обработан с ошибками");
    assert.equal(page.rows[0].productGroupName, "Вода");
});

test("в таблице документов товарная группа подписана по-русски", () => {
    const body = documentsBody(documentsView());
    const table = findNode(body, (node) => node.id === "gisMtDocumentsTable");

    assert.ok(table.columns.some((column) => column.id === "productGroupName"));
});

test("в таблице документов организация идёт сразу после вида", () => {
    const body = documentsBody(documentsView());
    const table = findNode(body, (node) => node.id === "gisMtDocumentsTable");
    const index = table.columns.findIndex((column) => column.id === "kind");
    const column = table.columns[index + 1];

    assert.equal(column.id, "organisationInn");
    assert.equal(column.header, "Организация");
    assert.equal(column.width, 260);

    globalThis.webix = { template: { escape: (value) => String(value ?? "") } };
    try {
        assert.equal(column.template({ organisationInn: "7701" }), "<span title=\"7701\">7701</span>");
    }
    finally {
        delete globalThis.webix;
    }
});

test("статус документов выбирается из списка, а не вводится строкой", () => {
    const body = documentsBody(documentsView());
    const status = findNode(body, (node) => node.id === "gisMtDocumentsStatus");

    assert.equal(status.view, "richselect");
    assert.equal(status.value, ALL_FILTER_VALUE);
    assert.deepEqual(status.options, [
        { id: ALL_FILTER_VALUE, value: "Все статусы" },
        { id: "awaiting_gis", value: "Ожидают статус ГИС МТ" }
    ]);
    assert.equal(typeof status.on.onChange, "function");
    assert.equal(status.on.onTimedKeyPress, undefined);
});

test("загрузка документов наполняет список уникальными статусами", async () => {
    const view = documentsView();
    documentsBody(view);
    const page = useDocuments(view, () => ({
        rows: [
            documentRow({ number: "u1", status: "CHECKED_OK" }),
            documentRow({ number: "u2", status: "CHECKED_OK" }),
            documentRow({ number: "r1", kind: "receipt", status: "sent", statusLabel: "Отправлен" }),
            documentRow({ number: "e1", status: "" })
        ],
        hasMore: false
    }));

    try {
        await loadDocuments(view);
    }
    finally {
        page.cleanup();
    }

    assert.deepEqual(page.status.options, [
        { id: ALL_FILTER_VALUE, value: "Все статусы" },
        { id: "awaiting_gis", value: "Ожидают статус ГИС МТ" },
        { id: "CHECKED_OK", value: "CHECKED_OK" },
        { id: "sent", value: "Отправлен" }
    ]);
    assert.equal(page.status.value, ALL_FILTER_VALUE);
    assert.equal(page.rows.find((row) => row.number === "r1").status, "Отправлен");
    assert.equal(page.rows.find((row) => row.number === "r1").statusCode, "sent");
    assert.ok(page.endpoints.some((endpoint) => endpoint.includes("/documents?")));
    assert.ok(page.endpoints.filter((endpoint) => endpoint.includes("/documents?")).every((endpoint) => !endpoint.includes("status=")));
});

test("следующая страница дописывает статусы, которых ещё не было", async () => {
    const view = documentsView();
    documentsBody(view);
    const pages = [
        { rows: [documentRow({ number: "u1", status: "CHECKED_OK" })], hasMore: true },
        { rows: [documentRow({ number: "r1", kind: "receipt", status: "sent", statusLabel: "Отправлен" })], hasMore: false }
    ];
    let index = 0;
    const page = useDocuments(view, () => pages[Math.min(index++, pages.length - 1)]);

    try {
        await loadDocuments(view);
    }
    finally {
        page.cleanup();
    }

    assert.deepEqual(
        page.status.options.map((option) => option.id),
        [ALL_FILTER_VALUE, "awaiting_gis", "CHECKED_OK", "sent"]);
    assert.equal(page.status.options[3].value, "Отправлен");
});

test("отбор по статусу оставляет в списке статусы, загруженные без отбора", async () => {
    const view = documentsView();
    documentsBody(view);
    let filtered = false;
    const page = useDocuments(view, () => ({
        rows: filtered
            ? [documentRow({ number: "u1", status: "CHECKED_OK" })]
            : [
                documentRow({ number: "u1", status: "CHECKED_OK" }),
                documentRow({ number: "r1", kind: "receipt", status: "sent", statusLabel: "Отправлен" })
            ],
        hasMore: false
    }));

    try {
        await loadDocuments(view);
        filtered = true;
        page.status.value = "CHECKED_OK";
        await loadDocuments(view);
    }
    finally {
        page.cleanup();
    }

    assert.deepEqual(
        page.status.options.map((option) => option.id),
        [ALL_FILTER_VALUE, "awaiting_gis", "CHECKED_OK", "sent"]);
    assert.equal(page.status.value, "CHECKED_OK");
    const documents = page.endpoints.filter((endpoint) => endpoint.includes("/documents?"));
    assert.match(documents.at(-1), /status=CHECKED_OK/);
});

test("смена организации собирает список статусов заново", async () => {
    const view = documentsView();
    documentsBody(view);
    const page = useDocuments(view, (endpoint) => ({
        rows: endpoint.includes("organizationInn=222")
            ? [documentRow({ number: "r1", kind: "receipt", status: "sent", statusLabel: "Отправлен" })]
            : [documentRow({ number: "u1", status: "CHECKED_OK" })],
        hasMore: false
    }), { inns: ["111", "222"] });

    try {
        await loadDocuments(view);
        page.inn.value = "222";
        page.status.value = "CHECKED_OK";
        await loadDocuments(view);
    }
    finally {
        page.cleanup();
    }

    assert.equal(page.status.value, ALL_FILTER_VALUE);
    assert.deepEqual(page.status.options, [
        { id: ALL_FILTER_VALUE, value: "Все статусы" },
        { id: "awaiting_gis", value: "Ожидают статус ГИС МТ" },
        { id: "sent", value: "Отправлен" }
    ]);
    const documents = page.endpoints.filter((endpoint) => endpoint.includes("/documents?"));
    assert.match(documents.at(-1), /organizationInn=222/);
    assert.doesNotMatch(documents.at(-1), /status=/);
});

test("отбор «Ожидают статус ГИС МТ» уходит на сервер кодом awaiting_gis", async () => {
    const view = documentsView();
    documentsBody(view);
    const page = useDocuments(view, () => ({
        rows: [documentRow({ number: "r1", kind: "receipt", status: "sent", statusLabel: "Отправлен" })],
        hasMore: false
    }));

    try {
        page.status.value = "awaiting_gis";
        await loadDocuments(view);
    }
    finally {
        page.cleanup();
    }

    const documents = page.endpoints.filter((endpoint) => endpoint.includes("/documents?"));
    assert.match(documents.at(-1), /status=awaiting_gis/);
});

test("между кнопкой «Обновить» и полем организации есть отступ", () => {
    const body = documentsBody(documentsView());
    const row = findNode(body, (node) => node.cols?.some((child) => child.view === "button"));
    const index = row.cols.findIndex((child) => child.view === "button");

    assert.equal(row.cols[index + 1].view, "spacer");
    assert.equal(row.cols[index + 1].width, 10);
});

test("кнопка «Обновить» заново запрашивает первую страницу с текущим отбором", async () => {
    const view = documentsView();
    const body = documentsBody(view);
    const button = findNode(body, (node) => node.view === "button");
    const rows = [];
    const endpoints = [];

    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint) => {
            endpoints.push(endpoint);

            if (endpoint === "/api/gis-mt/filters") {
                return Promise.resolve({
                    result: true,
                    value: [{ inn: "246109570307", name: "Большаков С.А.", productGroups: [] }]
                });
            }

            return Promise.resolve({
                result: true,
                value: {
                    rows: [{
                        id: "u50",
                        kind: "upd",
                        number: "u50",
                        date: "2026-11-19T09:00:00.000Z",
                        loadedAt: "2026-11-19T12:00:00.000Z",
                        status: "CHECKED_OK",
                        statusLabel: "CHECKED_OK",
                        marksCount: 1,
                        productGroup: "milk"
                    }],
                    hasMore: false
                }
            });
        }
    };

    const table = {
        clearAll() {
            rows.length = 0;
        },
        parse(next) {
            rows.push(...next);
        },
        count() {
            return rows.length;
        },
        showProgress() {},
        hideProgress() {},
        showOverlay() {},
        hideOverlay() {},
        getScrollState() {
            return { y: 0 };
        },
        $height: 400
    };

    globalThis.webix = {
        message() {},
        extend() {},
        ProgressBar: {},
        OverlayBox: {}
    };
    globalThis.$$ = (id) => {
        if (id === view.NAMES.documentsInn) {
            return {
                getValue: () => "246109570307",
                setValue() {},
                define() {},
                refresh() {},
                blockEvent() {},
                unblockEvent() {}
            };
        }

        if (id === view.NAMES.documentsStatus)
            return selectStub("CHECKED_OK");

        return id === view._documentsTable.id ? table : null;
    };

    try {
        assert.equal(button.value, "Обновить");
        assert.equal(button.width, 110);

        button.click();
        // Цепочка запроса без таймеров: к следующей задаче очереди она уже завершена.
        await new Promise((resolve) => setTimeout(resolve, 0));
    }
    finally {
        delete globalThis.webix;
        delete globalThis.$$;
    }

    assert.equal(endpoints.length, 2, endpoints.join(" | "));
    assert.equal(endpoints[0], "/api/gis-mt/filters");
    assert.match(endpoints[1], /organizationInn=246109570307/);
    assert.match(endpoints[1], /status=CHECKED_OK/);
    assert.doesNotMatch(endpoints[1], /before=/);
    assert.equal(rows.length, 1);
    assert.equal(rows[0].kind, "УПД");
});

function selectStub(value) {
    return {
        value,
        options: [],
        getValue() {
            return this.value;
        },
        setValue(next) {
            this.value = next;
        },
        define(name, options) {
            if (name === "options")
                this.options = options;
        },
        refresh() {},
        blockEvent() {},
        unblockEvent() {},
        enable() {},
        disable() {}
    };
}

function documentRow({ number, kind = "upd", status, statusLabel }) {
    return {
        id: number,
        kind,
        number,
        date: "2026-11-19T09:00:00.000Z",
        loadedAt: "2026-11-19T12:00:00.000Z",
        status,
        statusLabel: statusLabel ?? status,
        marksCount: 1,
        productGroup: "milk"
    };
}

function useDocuments(view, pageFor, { inns = ["111"] } = {}) {
    const rows = [];
    const endpoints = [];
    const inn = selectStub(inns[0]);
    const status = selectStub(ALL_FILTER_VALUE);
    const organizations = inns.map((id) => ({ inn: id, name: id, productGroups: [] }));

    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint) => {
            endpoints.push(endpoint);

            if (endpoint === "/api/gis-mt/filters") {
                return Promise.resolve({ result: true, value: organizations });
            }

            return Promise.resolve({ result: true, value: pageFor(endpoint) });
        }
    };

    const table = {
        clearAll() {
            rows.length = 0;
        },
        parse(next) {
            rows.push(...next);
        },
        count() {
            return rows.length;
        },
        showProgress() {},
        hideProgress() {},
        showOverlay() {},
        hideOverlay() {},
        getScrollState() {
            return { y: 0 };
        },
        $height: 400
    };

    globalThis.webix = {
        message() {},
        extend() {},
        ProgressBar: {},
        OverlayBox: {}
    };
    globalThis.$$ = (id) => {
        if (id === view.NAMES.documentsInn)
            return inn;

        if (id === view.NAMES.documentsStatus)
            return status;

        return id === view._documentsTable.id ? table : null;
    };

    return {
        rows,
        endpoints,
        inn,
        status,
        cleanup() {
            delete globalThis.webix;
            delete globalThis.$$;
        }
    };
}
