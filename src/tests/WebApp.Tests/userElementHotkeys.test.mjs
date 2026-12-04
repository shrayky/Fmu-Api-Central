import test from "node:test";
import assert from "node:assert/strict";

// Webix, окна и кнопки по id в тесте подменяются: горячие клавиши проверяются
// через ту же карту UIManager, куда их складывает Webix.
const hotkeys = new Map();
const views = new Map();
let lastWindowConfig = null;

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
    },
    ui(config) {
        lastWindowConfig = config;
        return { show() {} };
    }
};
globalThis.$$ = (id) => views.get(id) ?? null;

const view = (await import(
    "../../Presentation/WebApp/WebApp/wwwroot/js/modules/users/userElementView.js"
)).default;

function setUp() {
    hotkeys.clear();
    views.clear();
    lastWindowConfig = null;

    const state = {
        userOpen: true,
        userClosed: 0,
        userSaved: 0,
        passwordOpen: true,
        passwordClosed: 0,
        passwordSaved: 0,
        pickOpen: true,
        pickClosed: 0,
        pickAdded: 0
    };

    views.set(view.NAMES.windowId, {
        isVisible: () => state.userOpen,
        close() {
            state.userClosed += 1;
            state.userOpen = false;
        }
    });
    views.set(view.NAMES.cancelButton, {
        isEnabled: () => true,
        config: {
            click() {
                state.userClosed += 1;
                state.userOpen = false;
            }
        }
    });
    views.set(view.NAMES.saveButton, {
        isEnabled: () => true,
        config: { click: () => { state.userSaved += 1; } }
    });

    views.set(view.NAMES.passwordWindowId, {
        isVisible: () => state.passwordOpen,
        close() {
            state.passwordClosed += 1;
            state.passwordOpen = false;
        }
    });
    views.set(view.NAMES.passwordCancelButton, {
        isEnabled: () => true,
        config: {
            click() {
                state.passwordClosed += 1;
                state.passwordOpen = false;
            }
        }
    });
    views.set(view.NAMES.passwordSaveButton, {
        isEnabled: () => true,
        config: { click: () => { state.passwordSaved += 1; } }
    });

    views.set(view.NAMES.pickWindow, {
        isVisible: () => state.pickOpen,
        close() {
            state.pickClosed += 1;
            state.pickOpen = false;
        },
        destructor() {}
    });
    views.set(view.NAMES.pickCancelButton, {
        isEnabled: () => true,
        config: {
            click() {
                state.pickClosed += 1;
                state.pickOpen = false;
            }
        }
    });
    views.set(view.NAMES.pickAddButton, {
        isEnabled: () => true,
        config: { click: () => { state.pickAdded += 1; } }
    });

    return state;
}

function press(key) {
    for (const handler of [...(hotkeys.get(key) || [])])
        handler(null, { key });
}

test("Esc закрывает окно пользователя, пока оно верхнее", () => {
    const state = setUp();
    view._setHotkeys(view._userHotkeys());

    press("esc");

    assert.equal(state.userClosed, 1);
});

test("Alt+Enter сохраняет пользователя, пока окно верхнее", () => {
    const state = setUp();
    view._setHotkeys(view._userHotkeys());

    press("alt+enter");

    assert.equal(state.userSaved, 1);
});

test("пока открыто окно смены пароля, Esc не закрывает окно пользователя", () => {
    const state = setUp();
    view._setHotkeys(view._userHotkeys());
    view._setHotkeys(view._passwordHotkeys());

    press("esc");

    assert.equal(state.passwordClosed, 1);
    assert.equal(state.userClosed, 0);
});

test("Alt+Enter в окне смены пароля меняет пароль, а не сохраняет пользователя", () => {
    const state = setUp();
    view._setHotkeys(view._userHotkeys());
    view._setHotkeys(view._passwordHotkeys());

    press("alt+enter");

    assert.equal(state.passwordSaved, 1);
    assert.equal(state.userSaved, 0);
});

test("после закрытия окна смены пароля клавиши снова принадлежат окну пользователя", () => {
    const state = setUp();
    view._setHotkeys(view._userHotkeys());
    view._setHotkeys(view._passwordHotkeys());
    view._setHotkeys(view._userHotkeys());

    press("esc");

    assert.equal(state.userClosed, 1);
    assert.equal(state.passwordClosed, 0);
});

test("окно смены пароля забирает клавиши и возвращает их после закрытия", () => {
    const state = setUp();
    views.delete(view.NAMES.passwordWindowId);
    view._setHotkeys(view._userHotkeys());

    view._showChangePasswordDialog();

    // Окно создаётся по-настоящему уже за пределами теста: показываем его кнопки и окно.
    views.set(view.NAMES.passwordWindowId, { isVisible: () => true });
    views.set(view.NAMES.passwordCancelButton, {
        isEnabled: () => true,
        config: { click: () => { state.passwordClosed += 1; } }
    });

    press("esc");
    assert.equal(state.passwordClosed, 1);
    assert.equal(state.userClosed, 0);

    lastWindowConfig.on.onDestruct();
    press("esc");
    assert.equal(state.userClosed, 1);
});

test("окно выбора забирает клавиши и возвращает их после закрытия", () => {
    const state = setUp();
    view._setHotkeys(view._userHotkeys());

    view._pick("Выберите организацию", [{ id: "org-1", value: "ООО Ромашка" }], () => {
        state.pickAdded += 1;
    });

    press("esc");
    assert.equal(state.pickClosed, 1);
    assert.equal(state.userClosed, 0);

    lastWindowConfig.on.onDestruct();
    press("esc");
    assert.equal(state.userClosed, 1);
});

test("снятые клавиши ничего не делают", () => {
    const state = setUp();
    view._setHotkeys(view._userHotkeys());
    view._clearHotkeys();

    press("esc");
    press("alt+enter");

    assert.equal(state.userClosed, 0);
    assert.equal(state.userSaved, 0);
});

test("закрытое окно не реагирует на клавиши", () => {
    const state = setUp();
    state.userOpen = false;
    view._setHotkeys(view._userHotkeys());

    press("esc");
    press("alt+enter");

    assert.equal(state.userClosed, 0);
    assert.equal(state.userSaved, 0);
});

test("у кнопок окна пользователя нет своих горячих клавиш", () => {
    const buttons = view._createButtons(false, () => {}).cols
        .filter((element) => element?.view === "button");

    assert.equal(buttons.length, 2);
    for (const button of buttons)
        assert.equal(button.hotkey, undefined);
});
