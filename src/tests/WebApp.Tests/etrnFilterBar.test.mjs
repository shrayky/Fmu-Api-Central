import { test } from "node:test";
import assert from "node:assert/strict";
import { EtrnFilterBar } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/etrn/etrnFilterBar.js";

const ALL = "__all__";

// Строка отбора должна влезать в ноутбук 1366 px вместе с меню: иначе Webix прячет меню.
const MIN_ROW_WIDTH = 1100;


test("входящие ЭТрН открываются с отбором «Ожидает»", () => {
    const bar = new EtrnFilterBar({
        prefix: "etrnIncoming",
        organizations: [],
        withStatus: true,
        onChange() {},
    });
    const status = bar.config().elements.find((item) => item.id === "etrnIncomingStatusFilter");

    assert.equal(status.value, "Waiting");
});

test("пункт «все» не уходит в отбор организации и подключения", () => {
    globalThis.$$ = (id) => fakeSelect(id === "etrnIncomingStatusFilter" ? "Waiting" : ALL);

    try {
        const bar = new EtrnFilterBar({
            prefix: "etrnIncoming",
            organizations: [],
            withStatus: true,
            onChange() {},
        });

        assert.deepEqual(bar.values(), {
            organizationId: "",
            connectionId: "",
            status: "Waiting",
        });
    }
    finally {
        delete globalThis.$$;
    }
});

test("фирма без подключений выключает список подключений", () => {
    const organization = fakeSelect("o9");
    const connection = fakeSelect("c1");
    const selects = {
        etrnIncomingOrganizationFilter: organization,
        etrnIncomingConnectionFilter: connection,
    };
    globalThis.$$ = (id) => selects[id] ?? null;

    try {
        const bar = new EtrnFilterBar({
            prefix: "etrnIncoming",
            organizations: [{ id: "o1", name: "Ромашка", connections: [] }],
            onChange() {},
        });
        bar.apply([{ id: "o1", name: "Ромашка", connections: [] }]);

        assert.equal(organization.value, ALL);
        assert.equal(connection.enabled, false);
        assert.equal(connection.value, ALL);
    }
    finally {
        delete globalThis.$$;
    }
});

test("выбранная фирма открывает свои подключения", () => {
    const organization = fakeSelect("o1");
    const connection = fakeSelect(ALL);
    const selects = {
        etrnIncomingOrganizationFilter: organization,
        etrnIncomingConnectionFilter: connection,
    };
    globalThis.$$ = (id) => selects[id] ?? null;

    try {
        const organizations = [{
            id: "o1",
            name: "Ромашка",
            connections: [{ id: "c1", name: "СБИС" }],
        }];
        const bar = new EtrnFilterBar({ prefix: "etrnIncoming", organizations, onChange() {} });
        bar.apply(organizations);

        assert.equal(connection.enabled, true);
        assert.deepEqual(connection.options.map((option) => option.value), ["Все подключения", "СБИС"]);
    }
    finally {
        delete globalThis.$$;
    }
});

test("поля отбора ужимаются и не задают странице лишнюю ширину", () => {
    const bar = new EtrnFilterBar({
        prefix: "etrnIncoming",
        organizations: [],
        withStatus: true,
        withJournalSearch: true,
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
