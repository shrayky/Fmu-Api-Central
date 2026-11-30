/**
 * Статус ГИС МТ в списке организаций. В колонке — HTTP-код ответа, расшифровка (путь запроса и причина
 * отказа) — во всплывающей подсказке. Код 0 у включённой интеграции — сбой прохода: настоящий код ответа
 * лежит в описании строкой «путь вернул 500», а если ответа не было вовсе, остаётся 0.
 * Прочерк остаётся, только когда статуса нет или интеграция выключена.
 */
export function formatGisMtStatus(obj, emptyLabel = "—") {
    const status = obj?.gisMtLastStatus || {};
    const code = status.code;
    const description = String(status.description || "").trim();

    if (code === null || code === undefined || code === "") {
        return emptyLabel;
    }

    if (!obj?.trueApiEnabled) {
        return emptyLabel;
    }

    // Код 0 без описания показывать нечего: это пустой статус, а не ответ Честного знака.
    if (Number(code) === 0 && description.length === 0) {
        return emptyLabel;
    }

    const stored = Number(code);
    const known = Number.isFinite(stored);
    const httpCode = known && stored === 0 ? codeFromDescription(description) ?? stored : code;

    const ok = known && stored >= 200 && stored < 300;
    const color = ok ? "" : "color:#E74C3C;";
    const title = description.length > 0 ? ` title="${escapeHtml(description)}"` : "";
    const hint = title ? "cursor:help;" : "";

    return `<span style="${color}${hint}"${title}>${escapeHtml(String(httpCode))}</span>`;
}

/** Код ответа из текста отказа: «путь вернул 500» или «путь вернул код ошибки 401». */
function codeFromDescription(description) {
    const match = /вернул(?:\s+код\s+ошибки)?\s+(\d{3})(?!\d)/i.exec(description);
    return match ? Number(match[1]) : null;
}

function escapeHtml(value) {
    return value
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#39;");
}
