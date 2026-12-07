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

test("поставщик — список, а не поле ввода", () => {
    const bar = new EtrnFilterBar({
        prefix: "etrnIncoming",
        organizations: [],
        withJournalSearch: true,
        onChange() {},
    });
    const consignor = bar.config().elements.find((item) => item.id === "etrnIncomingConsignorFilter");

    assert.equal(consignor.view, "combo");
    assert.equal(consignor.newValues, true);
    assert.equal(consignor.value, ALL);
    assert.equal(consignor.options.body.data[0].value, "Все поставщики");
});

test("выбранный поставщик уходит в отбор, пункт «все» — нет", () => {
    const selects = {
        etrnIncomingOrganizationFilter: fakeSelect(ALL),
        etrnIncomingConnectionFilter: fakeSelect(ALL),
        etrnIncomingNumberFilter: fakeSelect(" 1434 "),
        etrnIncomingConsignorFilter: fakeSelect("ИП Чинькова Юлия"),
    };
    globalThis.$$ = (id) => selects[id] ?? null;

    try {
        const bar = new EtrnFilterBar({
            prefix: "etrnIncoming",
            withJournalSearch: true,
            onChange() {},
        });

        assert.equal(bar.values().number, "1434");
        assert.equal(bar.values().consignor, "ИП Чинькова Юлия");
        selects.etrnIncomingConsignorFilter.value = ALL;
        assert.equal(bar.values().consignor, undefined);
    }
    finally {
        delete globalThis.$$;
    }
});

test("загруженные документы наполняют поставщиков, следующая страница дополняет", () => {
    const consignor = fakeSelect(ALL);
    globalThis.$$ = (id) => id === "etrnIncomingConsignorFilter" ? consignor : null;

    try {
        const bar = new EtrnFilterBar({
            prefix: "etrnIncoming",
            withJournalSearch: true,
            onChange() {},
        });

        bar.fillConsignors([
            { consignor: "ООО Бета" },
            { consignor: "ИП Альфа" },
            { consignor: "ООО Бета" },
            { consignor: "  " },
            { consignor: "A & B" },
        ], true);
        bar.fillConsignors([{ consignor: "ООО Гамма" }, { consignor: "ИП Альфа" }], false);

        assert.deepEqual(optionIds(consignor.options), [
            ALL, encodeURIComponent("ИП Альфа"), encodeURIComponent("ООО Бета"),
            encodeURIComponent("ООО Гамма"), encodeURIComponent("A & B"),
        ]);
        assert.equal(optionList(consignor.options).find((option) => option.id === encodeURIComponent("A & B")).value, "A &amp; B");
        assert.equal(consignor.value, ALL);
    }
    finally {
        delete globalThis.$$;
    }
});

test("новая первая страница заменяет список и снимает пропавшего поставщика", () => {
    const consignor = fakeSelect("ООО Бета");
    globalThis.$$ = (id) => id === "etrnIncomingConsignorFilter" ? consignor : null;

    try {
        const bar = new EtrnFilterBar({
            prefix: "etrnIncoming",
            withJournalSearch: true,
            onChange() {},
        });

        bar.fillConsignors([{ consignor: "ИП Альфа" }], true);

        assert.deepEqual(optionIds(consignor.options), [ALL, encodeURIComponent("ИП Альфа")]);
        assert.equal(consignor.value, ALL);
    }
    finally {
        delete globalThis.$$;
    }
});

test("кнопка обновить очищает поставщика и запрашивает документы", () => {
    const consignor = fakeSelect("ИП Чинькова Юлия");
    consignor.options = [
        { id: ALL, value: "Все поставщики" },
        { id: "ИП Чинькова Юлия", value: "ИП Чинькова Юлия" },
    ];
    globalThis.$$ = (id) => id === "etrnIncomingConsignorFilter" ? consignor : fakeSelect(ALL);
    let refreshed = 0;

    try {
        const bar = new EtrnFilterBar({
            prefix: "etrnIncoming",
            withJournalSearch: true,
            onChange() { refreshed++; },
        });
        const button = bar.config().elements.find((item) => item.view === "button");
        button.click();

        assert.equal(consignor.value, ALL);
        assert.deepEqual(optionIds(consignor.options), [ALL]);
        assert.equal(refreshed, 1);
    }
    finally {
        delete globalThis.$$;
    }
});

test("введённая часть имени уходит в отбор, даже если пункта ещё нет", () => {
    const consignor = fakeSelect("171");
    consignor.getText = () => "Очаг";
    globalThis.$$ = (id) => id === "etrnIncomingConsignorFilter" ? consignor : null;

    try {
        const bar = new EtrnFilterBar({
            prefix: "etrnIncoming",
            withJournalSearch: true,
            onChange() {},
        });

        assert.equal(bar.values().consignor, "Очаг");
    }
    finally {
        delete globalThis.$$;
    }
});

test("длинное имя с кавычками помещается в список и уходит в отбор", () => {
    const name = 'Общество с ограниченной ответственностью "Очаг 678"';
    const consignor = fakeSelect(ALL);
    globalThis.$$ = (id) => id === "etrnIncomingConsignorFilter" ? consignor : null;

    try {
        const bar = new EtrnFilterBar({
            prefix: "etrnIncoming",
            withJournalSearch: true,
            onChange() {},
        });
        bar.fillConsignors([{ consignor: name }], true);

        const item = optionList(consignor.options).find((option) => option.id !== ALL);
        assert.equal(item.id.includes('"'), false);
        assert.equal(consignor.options.fitMaster, false);
        assert.ok(consignor.options.width > 220, `ширина списка ${consignor.options.width}`);
        consignor.value = item.id;
        assert.equal(bar.values().consignor, name);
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

function optionList(options) {
    return options.body?.data ?? options;
}

function optionIds(options) {
    return optionList(options).map((option) => option.id);
}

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
