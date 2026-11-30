import test from "node:test";
import assert from "node:assert/strict";

// Webix, окна и кнопки по id в тесте подменяются: горячие клавиши карточки проверяются
// через ту же карту UIManager, куда их складывает Webix.
const hotkeys = new Map();
const views = new Map();

globalThis.webix = {
    UIManager: {
        addHotKey(key, handler) {
            if (!hotkeys.has(key))
                hotkeys.set(key, []);
            hotkeys.get(key).push(handler);
        },
        removeHotKey(key, handler) {
            const handlers = hotkeys.get(key);
            if (!handlers)
                return;

            const rest = handlers.filter((item) => item !== handler);
            if (rest.length)
                hotkeys.set(key, rest);
            else
                hotkeys.delete(key);
        }
    }
};
globalThis.$$ = (id) => views.get(id) ?? null;

const view = (await import(
    "../../Presentation/WebApp/WebApp/wwwroot/js/modules/organization/organizationElementView.js"
)).default;

function openCard() {
    hotkeys.clear();
    views.clear();

    const card = { closed: 0, saved: 0, open: true };
    views.set(view.NAMES.windowId, {
        isVisible: () => card.open,
        close() {
            card.closed += 1;
            card.open = false;
        }
    });
    views.set(view.NAMES.saveButton, {
        isEnabled: () => true,
        define() {},
        config: { click: () => { card.saved += 1; } }
    });
    views.set(view.NAMES.cancelButton, {
        isEnabled: () => true,
        define() {},
        config: {
            click: () => {
                card.closed += 1;
                card.open = false;
            }
        }
    });

    return card;
}

function press(key) {
    for (const handler of [...(hotkeys.get(key) || [])])
        handler(null, { key });
}

test("Esc закрывает карточку организации, пока она верхняя", () => {
    const card = openCard();
    view._setOrganizationHotkeys(true);

    press("esc");

    assert.equal(card.closed, 1);
});

test("пока открыто окно торговой точки, Esc карточку не закрывает", () => {
    const card = openCard();
    view._setOrganizationHotkeys(true);
    // Так карточка отдаёт клавиши окну торговой точки.
    view._setOrganizationHotkeys(false);

    press("esc");

    assert.equal(card.closed, 0);
});

test("после закрытия торговой точки Esc снова закрывает карточку", () => {
    const card = openCard();
    view._setOrganizationHotkeys(true);
    view._setOrganizationHotkeys(false);
    view._setOrganizationHotkeys(true);

    press("esc");

    assert.equal(card.closed, 1);
});

test("Alt+Enter сохраняет карточку, пока она верхняя", () => {
    const card = openCard();
    view._setOrganizationHotkeys(true);

    press("alt+enter");

    assert.equal(card.saved, 1);
});

test("пока открыто окно торговой точки, Alt+Enter карточку не сохраняет", () => {
    const card = openCard();
    view._setOrganizationHotkeys(true);
    view._setOrganizationHotkeys(false);

    press("alt+enter");

    assert.equal(card.saved, 0);
});

test("повторная подписка не удваивает действие клавиши", () => {
    const card = openCard();
    view._setOrganizationHotkeys(true);
    view._setOrganizationHotkeys(true);

    press("esc");

    assert.equal(card.closed, 1);
});

test("закрытая карточка не реагирует на клавиши", () => {
    const card = openCard();
    view._setOrganizationHotkeys(true);
    card.open = false;

    press("esc");
    press("alt+enter");

    assert.equal(card.closed, 0);
    assert.equal(card.saved, 0);
});

test("у кнопок карточки нет своих горячих клавиш", () => {
    const buttons = view._createButtons(() => {}, () => {}).cols;

    assert.equal(buttons[0].hotkey, undefined);
    assert.equal(buttons[1].hotkey, undefined);
});
