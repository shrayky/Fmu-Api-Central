import test from "node:test";
import assert from "node:assert/strict";
import gisMtService from "../../Presentation/WebApp/WebApp/wwwroot/js/services/gisMtService.js";

function stubFetch() {
    const calls = [];
    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint) => {
            calls.push(endpoint);
            return Promise.resolve({ result: true, value: { rows: [], hasMore: false } });
        }
    };

    return calls;
}

test("журнал запросов запрашивается по skip и limit, как в Ветис и ЭТрН", async () => {
    const calls = stubFetch();

    await gisMtService.requests({ organizationInn: "246109570307" }, 50, 50);

    assert.equal(calls.length, 1);
    assert.match(calls[0], /^\/api\/gis-mt\/requests\?/);
    assert.match(calls[0], /organizationInn=246109570307/);
    assert.match(calls[0], /skip=50/);
    assert.match(calls[0], /limit=50/);
});

test("пустой отбор не уходит в запрос", async () => {
    const calls = stubFetch();

    await gisMtService.requests({ organizationInn: "", status: "" });

    assert.doesNotMatch(calls[0], /organizationInn/);
    assert.doesNotMatch(calls[0], /status/);
});

test("каталог фильтруется по GTIN и товарной группе", async () => {
    const calls = stubFetch();

    await gisMtService.catalog({ gtin: "0461", productGroup: "milk" }, 100, 50);

    assert.match(calls[0], /^\/api\/gis-mt\/catalog\?/);
    assert.match(calls[0], /gtin=0461/);
    assert.match(calls[0], /productGroup=milk/);
    assert.match(calls[0], /skip=100/);
    assert.match(calls[0], /limit=50/);
});

test("отчёт просрочки берёт организацию и группу и не берёт поиск", async () => {
    const calls = stubFetch();

    await gisMtService.expiredReport(
        { organizationInn: "7701", productGroup: "water", search: "046", expired: "yes" },
        "marks");

    assert.match(calls[0], /^\/api\/gis-mt\/reports\/expired\?/);
    assert.match(calls[0], /organizationInn=7701/);
    assert.match(calls[0], /productGroup=water/);
    assert.match(calls[0], /kind=marks/);
    assert.doesNotMatch(calls[0], /search=/);
    assert.doesNotMatch(calls[0], /expired=/);
});

test("страница полного отчёта запрашивает одну группу и не берёт поиск", async () => {
    const calls = stubFetch();

    await gisMtService.expiredReportPage(
        { organizationInn: "7701", productGroup: "water", search: "046" },
        50,
        50);

    assert.match(calls[0], /^\/api\/gis-mt\/reports\/expired\?/);
    assert.match(calls[0], /organizationInn=7701/);
    assert.match(calls[0], /productGroup=water/);
    assert.match(calls[0], /kind=marks/);
    assert.match(calls[0], /skip=50/);
    assert.match(calls[0], /limit=50/);
    assert.doesNotMatch(calls[0], /search=/);
});

test("файл группы запрашивается как файл, а не как таблица", async () => {
    const calls = [];
    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint, options) => {
            calls.push({ endpoint, options });
            return Promise.resolve({ result: true, value: "blob", fileName: "gismt-expired.csv" });
        }
    };

    const file = await gisMtService.expiredReportFile({
        organizationInn: "7701",
        productGroup: "water",
        organizationName: "Фирма",
        groupName: "Вода",
        formedAt: "30.11.2026 15:40",
        search: "046"
    }, "csv");

    assert.match(calls[0].endpoint, /\/reports\/expired\/file\?/);
    assert.match(calls[0].endpoint, /format=csv/);
    assert.match(calls[0].endpoint, /organizationInn=7701/);
    assert.match(calls[0].endpoint, /groupName=/);
    assert.doesNotMatch(calls[0].endpoint, /search=/);
    assert.equal(calls[0].options.responseType, "blob");
    assert.equal(file.fileName, "gismt-expired.csv");
});

test("остатки ищутся по sGTIN или КИ", async () => {
    const calls = stubFetch();

    await gisMtService.marks({ organizationInn: "1", search: "0465005730624021" });

    assert.match(calls[0], /search=0465005730624021/);
});

test("карточка документа запрашивается по номеру", async () => {
    const calls = stubFetch();

    await gisMtService.document("ON_NSCHFDOPPR_2PS-2464122");

    assert.equal(calls[0], "/api/gis-mt/documents/ON_NSCHFDOPPR_2PS-2464122");
});

test("карточка акта списания запрашивается по идентификатору", async () => {
    const calls = stubFetch();

    await gisMtService.receipt("a1b2c3");

    assert.equal(calls[0], "/api/gis-mt/receipts/a1b2c3");
});

test("черновик акта отправляется POST-запросом", async () => {
    const requests = [];
    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint, options) => {
            requests.push({ endpoint, method: options?.method });
            return Promise.resolve({ result: true, value: { id: "a1b2c3", status: "sent" } });
        }
    };

    const card = await gisMtService.sendReceipt("a1b2c3");

    assert.deepEqual(requests, [{ endpoint: "/api/gis-mt/receipts/a1b2c3/send", method: "POST" }]);
    assert.equal(card.status, "sent");
});

test("акт с ошибкой возвращается в черновик POST-запросом", async () => {
    const requests = [];
    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint, options) => {
            requests.push({ endpoint, method: options?.method });
            return Promise.resolve({ result: true, value: { id: "a1b2c3", status: "draft" } });
        }
    };

    const card = await gisMtService.returnReceipt("a1b2c3");

    assert.deepEqual(requests, [{ endpoint: "/api/gis-mt/receipts/a1b2c3/return", method: "POST" }]);
    assert.equal(card.status, "draft");
});

test("принятый Честным знаком акт дописывается POST-запросом", async () => {
    const requests = [];
    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint, options) => {
            requests.push({ endpoint, method: options?.method });
            return Promise.resolve({ result: true, value: { id: "a1b2c3", status: "sent" } });
        }
    };

    const card = await gisMtService.finishReceipt("a1b2c3");

    assert.deepEqual(requests, [{ endpoint: "/api/gis-mt/receipts/a1b2c3/finish", method: "POST" }]);
    assert.equal(card.status, "sent");
});

test("статус отправленного акта проверяется POST-запросом", async () => {
    const requests = [];
    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint, options) => {
            requests.push({ endpoint, method: options?.method });
            return Promise.resolve({ result: true, value: { id: "a1b2c3", status: "sent", gisMtStatus: "CHECKED_NOT_OK" } });
        }
    };

    const card = await gisMtService.statusReceipt("a1b2c3");

    assert.deepEqual(requests, [{ endpoint: "/api/gis-mt/receipts/a1b2c3/status", method: "POST" }]);
    assert.equal(card.gisMtStatus, "CHECKED_NOT_OK");
});

test("документы листаются курсором даты, остатки — по закладке", async () => {
    const calls = stubFetch();

    await gisMtService.documents({ organizationInn: "1", status: "draft" }, "2026-11-18T12:00:00.000Z", "u49");
    await gisMtService.marks({ productGroup: "milk" }, "g1AAA", 50);

    assert.match(calls[0], /before=2026-11-18T12/);
    assert.match(calls[0], /beforeNumber=u49/);
    assert.match(calls[0], /status=draft/);
    assert.doesNotMatch(calls[0], /page=/);
    assert.doesNotMatch(calls[0], /Черновик/);
    assert.match(calls[1], /bookmark=g1AAA/);
    assert.doesNotMatch(calls[1], /skip=/);
    assert.match(calls[1], /limit=50/);
    assert.match(calls[1], /productGroup=milk/);
});
