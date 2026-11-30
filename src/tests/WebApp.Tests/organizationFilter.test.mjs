import test from "node:test";
import assert from "node:assert/strict";
import {
    ALL_FILTER_VALUE,
    fillDependentSelect,
    fillOrganizationSelect,
    filterValue,
    organizationByValue,
    organizationOptions
} from "../../Presentation/WebApp/WebApp/wwwroot/js/utils/organizationFilter.js";

/** Поле отбора для тестов: помнит опции, значение и включённость. */
function fakeSelect(value = "") {
    return {
        value,
        options: [],
        enabled: true,
        eventsBlocked: false,
        getValue() {
            return this.value;
        },
        setValue(next) {
            this.value = next;
        },
        define(name, options) {
            assert.equal(name, "options");
            this.options = options;
        },
        refresh() {},
        blockEvent() {
            this.eventsBlocked = true;
        },
        unblockEvent() {
            this.eventsBlocked = false;
        },
        enable() {
            this.enabled = true;
        },
        disable() {
            this.enabled = false;
        }
    };
}

function withSelects(selects, run) {
    globalThis.$$ = (name) => selects[name] ?? null;

    try {
        return run();
    }
    finally {
        delete globalThis.$$;
    }
}

const ORGANIZATIONS = [
    { id: "7701", name: "Большаков С.А." },
    { id: "7702", name: "Ромашка" }
];

test("пункт «все» сбрасывает отбор, остальные значения уходят как есть", () => {
    const select = fakeSelect(ALL_FILTER_VALUE);
    withSelects({ inn: select }, () => {
        assert.equal(filterValue("inn"), "");

        select.value = "7701";
        assert.equal(filterValue("inn"), "7701");

        select.value = "";
        assert.equal(filterValue("inn"), "");
    });
});

test("пустое поле отбора даёт пустую строку", () => {
    withSelects({}, () => assert.equal(filterValue("org"), ""));
});

test("список организаций начинается с пункта «все» и повторяет порядок сервера", () => {
    const options = organizationOptions(ORGANIZATIONS);

    assert.deepEqual(options.map((option) => option.value), ["Все организации", "Большаков С.А.", "Ромашка"]);
    assert.equal(options[0].id, ALL_FILTER_VALUE);
});

test("подпись пункта берётся из label, если сервер её прислал", () => {
    const options = organizationOptions([
        { id: "246109570307", name: "Большаков С.А.", label: "Большаков С.А. (246109570307)" }
    ]);

    assert.equal(options[1].value, "Большаков С.А. (246109570307)");
});

test("своя подпись пункта: Ветис дописывает число непринятых", () => {
    const options = organizationOptions(
        [{ id: "o1", name: "Ромашка", notAcceptedCount: 7 }],
        { allLabel: "Все организации", label: (item) => `${item.name} (${item.notAcceptedCount})` }
    );

    assert.equal(options[1].value, "Ромашка (7)");
});

test("выбранная организация ищется по ключу отбора", () => {
    assert.equal(organizationByValue(ORGANIZATIONS, "7702")?.name, "Ромашка");
    assert.equal(organizationByValue(ORGANIZATIONS, ALL_FILTER_VALUE), null);
    assert.equal(organizationByValue(ORGANIZATIONS, "999"), null);
    assert.equal(organizationByValue([], "7701"), null);
});

test("перезаливка списка оставляет выбор, если фирма ещё в списке", () => {
    const select = fakeSelect("7702");

    const selected = withSelects({ inn: select }, () => fillOrganizationSelect("inn", ORGANIZATIONS));

    assert.equal(selected?.id, "7702");
    assert.equal(select.value, "7702");
    assert.equal(select.options.length, 3);
    assert.equal(select.eventsBlocked, false);
});

test("пропавшая из списка фирма сбрасывает отбор на «все»", () => {
    const select = fakeSelect("999");

    const selected = withSelects({ inn: select }, () => fillOrganizationSelect("inn", ORGANIZATIONS));

    assert.equal(selected, null);
    assert.equal(select.value, ALL_FILTER_VALUE);
});

test("зависимый список сохраняет пункт, только если он ещё есть", () => {
    const select = fakeSelect("e1");
    const options = [
        { id: ALL_FILTER_VALUE, value: "Все предприятия" },
        { id: "e1", value: "Ферма" }
    ];

    const value = withSelects({ enterprise: select }, () => fillDependentSelect("enterprise", options, { keep: "e1" }));

    assert.equal(value, "e1");
    assert.equal(select.value, "e1");
    assert.equal(select.enabled, true);

    const kept = withSelects({ enterprise: select }, () => fillDependentSelect("enterprise", options, { keep: "e2" }));

    assert.equal(kept, "");
    assert.equal(select.value, ALL_FILTER_VALUE);
});

test("без выбранной организации зависимый список выключается", () => {
    const select = fakeSelect("e1");

    withSelects({ enterprise: select }, () => fillDependentSelect("enterprise", [
        { id: ALL_FILTER_VALUE, value: "Все предприятия" }
    ], { keep: "e1", enabled: false }));

    assert.equal(select.enabled, false);
    assert.equal(select.value, ALL_FILTER_VALUE);
});

test("обёртка пунктов передаётся в поле как есть: список групп шире поля", () => {
    const select = fakeSelect();

    withSelects({ group: select }, () => fillDependentSelect(
        "group",
        [{ id: ALL_FILTER_VALUE, value: "Все группы" }],
        { wrap: (options) => ({ fitMaster: false, body: { data: options } }) }
    ));

    assert.equal(select.options.fitMaster, false);
    assert.equal(select.options.body.data[0].value, "Все группы");
});
