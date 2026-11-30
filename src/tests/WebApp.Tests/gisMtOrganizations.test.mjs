import test from "node:test";
import assert from "node:assert/strict";
import gisMtService from "../../Presentation/WebApp/WebApp/wwwroot/js/services/gisMtService.js";
import {
    fillOrganizations,
    groupOptions,
    loadOrganizations,
    organizationLabel
} from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtOrganizations.js";
import { ALL_FILTER_VALUE } from "../../Presentation/WebApp/WebApp/wwwroot/js/utils/organizationFilter.js";

globalThis.webix = { template: { escape: (value) => String(value ?? "") } };

const FILTERS = [{
    inn: "246109570307",
    name: "Большаков С.А.",
    productGroups: [
        { code: 8, name: "milk", groupName: "Молочная продукция" }
    ]
}];

function stubFilters(value = FILTERS) {
    const calls = [];
    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint) => {
            calls.push(endpoint);
            return Promise.resolve({ result: true, value });
        }
    };

    return calls;
}

function fakeSelect(value = "") {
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
            this.options = options;
        },
        refresh() {},
        blockEvent() {},
        unblockEvent() {}
    };
}

test("справочник отбора запрашивается отдельным ответом сервера и кэшируется на странице", async () => {
    const calls = stubFilters();
    const view = {};

    const first = await loadOrganizations(view);
    const second = await loadOrganizations(view);

    assert.deepEqual(calls, ["/api/gis-mt/filters"]);
    assert.equal(first, second);
    assert.deepEqual(first, [{
        id: "246109570307",
        name: "Большаков С.А.",
        label: "Большаков С.А. (246109570307)",
        groups: [{ id: "milk", value: "Молочная продукция" }]
    }]);
});

test("вкладки, открытые одновременно, делят один запрос справочника", async () => {
    const calls = stubFilters();
    const view = {};

    const [first, second] = await Promise.all([loadOrganizations(view), loadOrganizations(view)]);

    assert.deepEqual(calls, ["/api/gis-mt/filters"]);
    assert.equal(first, second);
});

test("после отказа справочник запрашивается снова", async () => {
    const calls = [];
    let fail = true;
    gisMtService.authService = {
        makeAuthenticatedRequest: (endpoint) => {
            calls.push(endpoint);

            return fail
                ? Promise.resolve({ result: false, error: "нет связи" })
                : Promise.resolve({ result: true, value: FILTERS });
        }
    };

    const view = {};
    await assert.rejects(() => loadOrganizations(view), /нет связи/);

    fail = false;
    const organizations = await loadOrganizations(view);

    assert.equal(calls.length, 2);
    assert.equal(organizations[0].id, "246109570307");
});

test("отбор организаций остаётся в списке после перезаливки и отдаёт ИНН", async () => {
    stubFilters();
    const select = fakeSelect("246109570307");
    globalThis.$$ = () => select;

    try {
        const inn = await fillOrganizations({}, "gisMtDocumentsInn");

        assert.equal(inn, "246109570307");
        assert.equal(select.value, "246109570307");
        assert.deepEqual(select.options.map((option) => option.value), ["Все организации", "Большаков С.А. (246109570307)"]);
    }
    finally {
        delete globalThis.$$;
    }
});

test("пункт «все» отдаёт пустой ИНН и не сбрасывает список", async () => {
    stubFilters();
    const select = fakeSelect(ALL_FILTER_VALUE);
    globalThis.$$ = () => select;

    try {
        assert.equal(await fillOrganizations({}, "gisMtDocumentsInn", "Все фирмы"), "");
        assert.equal(select.value, ALL_FILTER_VALUE);
        assert.equal(select.options[0].value, "Все фирмы");
    }
    finally {
        delete globalThis.$$;
    }
});

test("в таблицах видно название организации, а не ИНН", async () => {
    stubFilters();
    const view = {};
    await loadOrganizations(view);

    assert.equal(
        organizationLabel(view, "246109570307"),
        '<span title="246109570307">Большаков С.А.</span>'
    );
});

test("неизвестный ИНН остаётся подсказкой и текстом", () => {
    const view = { _organizations: [] };

    assert.equal(organizationLabel(view, "999"), '<span title="999">999</span>');
    assert.equal(organizationLabel(view, ""), '<span title=""></span>');
});

test("выпадающий список товарных групп шире поля отбора", () => {
    const options = groupOptions([{ id: ALL_FILTER_VALUE, value: "Все группы" }]);

    assert.equal(options.fitMaster, false);
    assert.ok(options.width > 0);
    assert.deepEqual(options.body.data.map((item) => item.value), ["Все группы"]);
});

test("каждому отбору отдаётся свой список групп, данные не делятся между полями", () => {
    const first = groupOptions([{ id: "milk", value: "Молочная продукция" }]);
    const second = groupOptions([]);

    assert.deepEqual(second.body.data, []);
    assert.equal(first.body.data.length, 1);
});
