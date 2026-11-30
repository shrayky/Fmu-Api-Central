import { dateOnly } from "./gisMtFormat.js";

export { reportPreamble } from "../reports/reportText.js";

/**
 * Пункты меню «Отчеты» на вкладке остатков.
 */
export function expiredReportMenu(labels) {
    return {
        id: "reports",
        value: labels.reports,
        submenu: [
            { id: "reports:short", value: labels.reportShort },
            { id: "reports:full", value: labels.reportFull }
        ]
    };
}

/**
 * Какой отчёт открывает пункт меню. Печать и CSV делаются уже в окне.
 */
export function expiredReportAction(id) {
    if (id === "reports:short")
        return { kind: "totals" };
    if (id === "reports:full")
        return { kind: "marks" };

    return null;
}

/**
 * Шапка отчёта. Пустой отбор вкладки пишется как «все»: иначе в файле не видно, что сужения не было.
 */
export function reportHeaderLines(title, formedAt, organization, group, total) {
    const lines = [
        ["Отчет", title],
        ["Дата формирования", formedAt],
        ["Организация", organization || "Все организации"],
        ["Товарная группа", group || "Все группы"]
    ];

    if (total !== undefined && total !== null)
        lines.push(["Марок", String(total)]);

    return lines;
}

/**
 * Диапазон открытой страницы. Ноль марок — не «1–0».
 */
export function pageLabel(skip, count, total) {
    if (!total)
        return "Нет марок";

    return `${skip + 1}–${skip + count} из ${total}`;
}

/**
 * Строки краткого отчёта: организация, группа и число марок. Имена берутся из справочника вкладки.
 */
export function summaryRows(totals, organizations) {
    return (totals || []).map((row) => ({
        organisationInn: row.organisationInn,
        productGroupId: row.productGroup,
        organization: organizationTitle(organizations, row.organisationInn),
        productGroup: groupTitle(organizations, row.organisationInn, row.productGroup),
        count: row.count
    }));
}

/**
 * Строки полного отчёта. GTIN нет: код — это sGTIN или КИ, его уже отдал сервер.
 */
export function markRows(marks, organizations) {
    return (marks || []).map((row) => ({
        organization: organizationTitle(organizations, row.organisationInn),
        productGroup: groupTitle(organizations, row.organisationInn, row.productGroup),
        name: row.name || "",
        code: row.code || "",
        expireDate: dateOnly(row.expireDate)
    }));
}

export function summaryColumns(labels) {
    return [
        { id: "organization", header: labels.reportOrganization, width: 240, template: (row) => cell(row.organization) },
        { id: "productGroup", header: labels.productGroup, width: 200, template: (row) => cell(row.productGroup) },
        { id: "count", header: labels.reportCount, width: 120 }
    ];
}

/**
 * Колонки полного отчёта. Шаблон обязателен: Webix рисует ячейку как разметку,
 * а в коде марки встречаются «&», «<» и «>».
 */
export function markColumns(labels) {
    return [
        { id: "organization", header: labels.reportOrganization, width: 240, template: (row) => cell(row.organization) },
        { id: "productGroup", header: labels.productGroup, width: 200, template: (row) => cell(row.productGroup) },
        { id: "name", header: labels.reportName, fillspace: true, template: (row) => cell(row.name) },
        { id: "code", header: labels.reportCode, width: 220, template: (row) => cell(row.code) },
        { id: "expireDate", header: labels.expireDate, width: 130 }
    ];
}

function cell(value) {
    return webix.template.escape(String(value ?? ""));
}

function organizationTitle(organizations, inn) {
    const organization = (organizations || []).find((item) => item.id === inn);

    return organization?.name || inn || "";
}

function groupTitle(organizations, inn, group) {
    const organization = (organizations || []).find((item) => item.id === inn);
    const named = organization?.groups?.find((item) => item.id === group)?.value;

    if (named)
        return named;

    for (const item of organizations || []) {
        const found = item.groups?.find((entry) => entry.id === group)?.value;
        if (found)
            return found;
    }

    return group || "";
}
