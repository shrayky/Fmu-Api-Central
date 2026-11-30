/**
 * Текст шапки и даты отчёта. Состав строк задаёт сам отчёт.
 * Пустой отбор пишется как «нет»: иначе в файле не видно, что сужения не было.
 */
export function listReportHeader(title, formedAt, filterText, pageNumber, rowCount, total) {
    return [
        ["Отчет", title],
        ["Дата формирования", formedAt],
        ["Отбор", filterText || "нет"],
        ["Страница", `${pageNumber}, ${rowCount} из ${total}`]
    ];
}

/**
 * Шапка печати над таблицей. В строки её класть нельзя: имя отчёта и отбор выглядят как данные.
 */
export function reportPreamble(headerLines) {
    return (headerLines || [])
        .map(([name, value]) => `${name}: ${value}`)
        .join("\n");
}

/**
 * Год из двух цифр — как в списке. Год 1 и раньше приходит с сервера как незаданная дата.
 */
export function reportStamp(value) {
    if (value == null || value === "")
        return "";

    const date = value instanceof Date ? value : new Date(value);
    if (Number.isNaN(date.getTime()) || date.getFullYear() <= 1)
        return "";

    const pad = (part) => String(part).padStart(2, "0");
    const year = String(date.getFullYear()).slice(-2);
    return `${pad(date.getDate())}.${pad(date.getMonth() + 1)}.${year} ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

export function reportCell(value) {
    return webix.template.escape(String(value ?? ""));
}
