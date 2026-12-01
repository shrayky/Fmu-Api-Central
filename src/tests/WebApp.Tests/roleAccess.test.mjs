import { test } from "node:test";
import assert from "node:assert/strict";
import { MENU_ITEMS } from "../../Presentation/WebApp/WebApp/wwwroot/js/config/menu.js";
import { visibleMenuItems } from "../../Presentation/WebApp/WebApp/wwwroot/js/config/menuAvailability.js";
import {
    canChangeInstances,
    canChangeOrganizations,
    canSeeMenu,
    homeMenu,
    normalizeRole,
    roleFromAccessToken,
    roleLabel
} from "../../Presentation/WebApp/WebApp/wwwroot/js/config/roleAccess.js";

const ids = (items) => items.map((item) => item.id);

function token(role) {
    const payload = Buffer.from(JSON.stringify({ role }), "utf8").toString("base64url");
    return `header.${payload}.sign`;
}

test("пустой токен читается как администратор", () => {
    assert.equal(roleFromAccessToken(""), "Administrator");
    assert.equal(normalizeRole(undefined), "Administrator");
});

test("роль из токена", () => {
    assert.equal(roleFromAccessToken(token("User")), "User");
    assert.equal(roleFromAccessToken(token("SupportManager")), "SupportManager");
    assert.equal(roleFromAccessToken(token("boss")), "User");
});

test("пользователь не видит закрытые разделы и не меняет записи", () => {
    const shown = ids(visibleMenuItems(MENU_ITEMS, true, true, true, "User"));
    for (const id of [
        "serverSettings", "couchDbSettings", "logs", "usersList", "service", "information",
        "softwareUpdates", "telegramBotSettings", "settingsSchemas", "instanceGroups"
    ])
        assert.equal(shown.includes(id), false, id);

    assert.ok(shown.includes("instanceMonitoring"));
    assert.ok(shown.includes("organizations"));
    assert.equal(canChangeInstances("User"), false);
    assert.equal(canChangeOrganizations("User"), false);
    assert.equal(homeMenu("User"), "instanceMonitoring");
});

test("менеджер поддержки не видит сервер и может менять записи", () => {
    assert.equal(canSeeMenu("SupportManager", "serverSettings"), false);
    assert.equal(canSeeMenu("SupportManager", "information"), false);
    assert.equal(canSeeMenu("SupportManager", "softwareUpdates"), true);
    assert.equal(canSeeMenu("SupportManager", "instanceGroups"), true);
    assert.equal(canChangeInstances("SupportManager"), true);
    assert.equal(homeMenu("SupportManager"), "instanceMonitoring");
    assert.equal(roleLabel("SupportManager"), "Менеджер поддержки");
});

test("администратор открывает информацию", () => {
    assert.equal(homeMenu("Administrator"), "information");
    assert.ok(ids(visibleMenuItems(MENU_ITEMS, false, false, false)).includes("usersList"));
});
