import test from "node:test";
import assert from "node:assert/strict";
import gisMtService from "../../Presentation/WebApp/WebApp/wwwroot/js/services/gisMtService.js";
import { documentsBody, fetchDocuments } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtDocumentsTab.js";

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
            refresh: "Обновить"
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
            return { getValue: () => "  CHECKED_OK " };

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
