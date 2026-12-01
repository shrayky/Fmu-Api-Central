export const ROLES = {
    ADMINISTRATOR: "Administrator",
    USER: "User",
    SUPPORT: "SupportManager"
};

export const ROLE_OPTIONS = [
    { id: ROLES.ADMINISTRATOR, value: "Администратор" },
    { id: ROLES.USER, value: "Пользователь" },
    { id: ROLES.SUPPORT, value: "Менеджер поддержки" }
];

const ADMIN_ONLY = new Set([
    "serverSettings",
    "couchDbSettings",
    "logs",
    "usersList",
    "service",
    "information"
]);

const HIDDEN_FROM_USER = new Set([
    ...ADMIN_ONLY,
    "softwareUpdates",
    "telegramBotSettings",
    "settingsSchemas",
    "instanceGroups"
]);

/** Пустая роль — старый токен без claim. Неизвестная не открывает меню администратора. */
export function normalizeRole(role) {
    if (!role)
        return ROLES.ADMINISTRATOR;

    if (role === ROLES.ADMINISTRATOR || role === ROLES.USER || role === ROLES.SUPPORT)
        return role;

    return ROLES.USER;
}

export function roleFromAccessToken(token) {
    if (!token)
        return ROLES.ADMINISTRATOR;

    const part = String(token).split(".")[1];
    if (!part)
        return ROLES.ADMINISTRATOR;

    try {
        const payload = JSON.parse(decodeBase64Url(part));
        return normalizeRole(payload.role);
    } catch {
        return ROLES.ADMINISTRATOR;
    }
}

export function canSeeMenu(role, menuId) {
    const normalized = normalizeRole(role);
    if (normalized === ROLES.ADMINISTRATOR)
        return true;

    if (normalized === ROLES.SUPPORT)
        return !ADMIN_ONLY.has(menuId);

    return !HIDDEN_FROM_USER.has(menuId);
}

export function canChangeInstances(role) {
    return normalizeRole(role) !== ROLES.USER;
}

export function canChangeOrganizations(role) {
    return normalizeRole(role) !== ROLES.USER;
}

export function homeMenu(role) {
    return canSeeMenu(role, "information") ? "information" : "instanceMonitoring";
}

export function roleLabel(role) {
    const normalized = normalizeRole(role);
    return ROLE_OPTIONS.find((item) => item.id === normalized)?.value || "Администратор";
}

function decodeBase64Url(value) {
    const base64 = value.replace(/-/g, "+").replace(/_/g, "/");
    const padded = base64 + "=".repeat((4 - base64.length % 4) % 4);
    return atob(padded);
}
