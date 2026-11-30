import test from "node:test";
import assert from "node:assert/strict";
import gisMtService from "../../Presentation/WebApp/WebApp/wwwroot/js/services/gisMtService.js";
import { requestsBody } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtRequestsTab.js";

function requestsView() {
    return {
        LABELS: {
            refresh: "Обновить",
            allOrganizations: "Все организации",
            requestWhen: "Время",
            requestMethod: "Метод",
            requestState: "Ответ",
            requestParameters: "Параметры",
            organization: "Организация",
            requestOk: "Успешно",
            requestFailed: "Ошибка"
        },
        NAMES: { requestsInn: "gisMtRequestsInn" }
    };
}

function fakeTable(rows) {
    return {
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
}

test("вкладка запросов перезапрашивает журнал при каждом показе", async () => {
    const view = requestsView();
    const body = requestsBody(view);
    const rows = [];
    const endpoints = [];

    assert.equal(typeof body.on?.onShow, "function");

    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint) => {
            endpoints.push(endpoint);

            if (endpoint === "/api/gis-mt/filters") {
                return Promise.resolve({ result: true, value: [] });
            }

            return Promise.resolve({
                result: true,
                value: {
                    rows: [{
                        id: "r1",
                        method: "lk/documents/create",
                        parameters: "pg=water; lines=414",
                        organisationInn: "246109570307",
                        completed: true,
                        error: "",
                        hasResponse: true,
                        createdAt: 1795607853
                    }],
                    hasMore: false
                }
            });
        }
    };

    globalThis.webix = { message() {}, extend() {}, ProgressBar: {}, OverlayBox: {} };
    globalThis.$$ = (id) => {
        if (id === view._requestsTable.id)
            return fakeTable(rows);

        return {
            getValue: () => "__all__",
            setValue() {},
            define() {},
            refresh() {},
            blockEvent() {},
            unblockEvent() {}
        };
    };

    try {
        body.on.onShow();
        await new Promise((resolve) => setTimeout(resolve, 0));
        await new Promise((resolve) => setTimeout(resolve, 0));
    }
    finally {
        delete globalThis.webix;
        delete globalThis.$$;
    }

    assert.equal(endpoints.length, 2);
    assert.equal(endpoints[0], "/api/gis-mt/filters");
    assert.match(endpoints[1], /^\/api\/gis-mt\/requests\?/);
    assert.doesNotMatch(endpoints[1], /organizationInn/);
    assert.equal(rows.length, 1);
    assert.equal(rows[0].method, "lk/documents/create");
});
