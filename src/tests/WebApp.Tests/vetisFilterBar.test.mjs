import { test } from "node:test";
import assert from "node:assert/strict";
import { VetisFilterBar } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/vetis/vetisFilterBar.js";

const ALL = "__all__";

// Строка отбора должна влезать в ноутбук 1366 px вместе с меню: иначе Webix прячет меню.
const MIN_ROW_WIDTH = 1100;


test("входящие открываются с отбором «Не принят»", () => {
    const bar = new VetisFilterBar({
        prefix: "vetisIncoming",
        organizations: [],
        withStatus: true,
        onChange() {},
    });
    const status = bar.config().elements.find((item) => item.id === "vetisIncomingStatusFilter");

    assert.equal(status.value, "notAccepted");
});

test("подпись организации в отборе несёт число непринятых документов", () => {
    const bar = new VetisFilterBar({
        prefix: "vetisIncoming",
        organizations: [{ id: "o1", name: "Ромашка", notAcceptedCount: 3, enterprises: [] }],
        onChange() {},
    });
    const organization = bar.config().elements.find((item) => item.id === "vetisIncomingOrganizationFilter");

    assert.deepEqual(organization.options.map((option) => option.value), ["Все организации", "Ромашка — 3"]);
});

test("пункт «все» не уходит в отбор организации", () => {
    globalThis.$$ = () => fakeSelect(ALL);

    try {
        const bar = new VetisFilterBar({ prefix: "vetisIncoming", organizations: [], onChange() {} });

        assert.deepEqual(bar.values(), { organizationId: "", enterpriseGuid: "" });
    }
    finally {
        delete globalThis.$$;
    }
});

test("фирма без предприятий выключает список предприятий и сбрасывает выбор", () => {
    const organization = fakeSelect("o9");
    const enterprise = fakeSelect("e1");
    const selects = {
        vetisIncomingOrganizationFilter: organization,
        vetisIncomingEnterpriseFilter: enterprise,
    };
    globalThis.$$ = (id) => selects[id] ?? null;

    try {
        const bar = new VetisFilterBar({
            prefix: "vetisIncoming",
            organizations: [{ id: "o1", name: "Ромашка", enterprises: [] }],
            onChange() {},
        });
        bar.apply([{ id: "o1", name: "Ромашка", enterprises: [] }]);

        assert.equal(organization.value, ALL);
        assert.equal(enterprise.enabled, false);
        assert.equal(enterprise.value, ALL);
    }
    finally {
        delete globalThis.$$;
    }
});

test("выбранная фирма открывает свои предприятия", () => {
    const organization = fakeSelect("o1");
    const enterprise = fakeSelect(ALL);
    const selects = {
        vetisIncomingOrganizationFilter: organization,
        vetisIncomingEnterpriseFilter: enterprise,
    };
    globalThis.$$ = (id) => selects[id] ?? null;

    try {
        const organizations = [{
            id: "o1",
            name: "Ромашка",
            enterprises: [
                { guid: "e1", name: "Ферма", notAcceptedCount: 2 },
                { guid: "e2", name: "Склад", notAcceptedCount: 0 },
            ],
        }];
        const bar = new VetisFilterBar({ prefix: "vetisIncoming", organizations, onChange() {} });
        bar.apply(organizations);

        assert.equal(enterprise.enabled, true);
        assert.deepEqual(enterprise.options.map((option) => option.value), ["Все предприятия", "Ферма — 2", "Склад"]);
    }
    finally {
        delete globalThis.$$;
    }
});

test("поля отбора ужимаются и не задают странице лишнюю ширину", () => {
    const bar = new VetisFilterBar({
        prefix: "vetisIncoming",
        organizations: [],
        withStatus: true,
        withVsd: true,
        withSalePoint: true,
        onChange() {},
    });
    const elements = bar.config().elements;
    const fields = elements.filter((element) => element.view !== "button");

    assert.ok(fields.length >= 5);
    for (const field of fields)
        assert.equal(field.width, undefined, `${field.id}: фиксированная ширина не даёт строке ужаться`);

    const minWidth = elements.reduce((sum, element) => sum + (element.minWidth || 0), 0);
    assert.ok(minWidth <= MIN_ROW_WIDTH, `строка отбора просит минимум ${minWidth} px`);
});

function fakeSelect(value = "") {
    return {
        value,
        options: [],
        enabled: true,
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
        unblockEvent() {},
        enable() {
            this.enabled = true;
        },
        disable() {
            this.enabled = false;
        }
    };
}
