import gisMtService from "../../services/gisMtService.js";
import { dateTime } from "./gisMtFormat.js";
import { organizationName } from "./gisMtOrganizations.js";
import { infoTemplate, openVetisWindow } from "../vetis/vetisWindow.js";

/**
 * Карточка входящего документа ГИС МТ: поля сверху, товары из тела документа и сам ответ doc/info.
 */
export async function openGisMtDocumentWindow(view, row) {
    let document;

    try {
        document = await gisMtService.document(row.number);
    } catch (error) {
        webix.message({ text: error.message, type: "error" });
        return;
    }

    const body = pretty(document.body);
    // Сервер отдаёт разобранный состав сразу; старые ответы разбираются на месте.
    const products = Array.isArray(document.products) && document.products.length > 0
        ? document.products.map(normalizeProduct)
        : documentProducts(document.body);

    const cells = [
        {
            header: productsHeader(view, products.length),
            body: {
                // Строки рисуем разметкой: таблица внутри вкладки к моменту открытия окна
                // может быть ещё не создана, а шаблон рисуется сразу.
                view: "scrollview",
                body: {
                    view: "template",
                    borderless: true,
                    template: products.length > 0
                        ? productsHtml(products)
                        : `<div class="gis-mt-empty">${webix.template.escape(view.LABELS.documentProductsEmpty)}</div>`
                }
            }
        },
        {
            header: view.LABELS.documentBody,
            body: body
                ? { view: "monaco", language: "json", readOnly: true, value: body }
                : { view: "template", borderless: true, template: view.LABELS.documentBodyEmpty }
        }
    ];

    openVetisWindow({
        id: "gisMtDocumentWindow",
        title: `${document.number} · ${dateTime(document.docDate)}`,
        fill: true,
        body: {
            rows: [
                infoTemplate(documentInfoLines(view, document), 230),
                {
                    view: "tabview",
                    cells
                }
            ]
        }
    });
}

/**
 * Строки шапки карточки: подпись, значение и правая часть строки — ИНН организации.
 * Название берётся из справочника организаций: карточка открывается из журнала,
 * где список уже загружен, а неизвестный ИНН остаётся значением без правой части.
 */
export function documentInfoLines(view, document) {
    const inn = document.organisationInn ?? "";
    const name = organizationName(view, inn);

    return [
        [view.LABELS.documentNumber, document.number],
        [view.LABELS.documentDate, dateTime(document.docDate)],
        [view.LABELS.documentKind, document.type],
        [view.LABELS.documentStatus, document.status],
        [view.LABELS.organization, name || inn, name && inn ? `ИНН ${inn}` : ""],
        [view.LABELS.seller, sellerLine(document)],
        [view.LABELS.deliveryAddress, document.deliveryAddress],
        [view.LABELS.productGroup, document.productGroupName || document.productGroup],
        [view.LABELS.documentMarks, String(document.marksCount ?? 0)]
    ];
}

/**
 * Поставщик и его реквизиты одной строкой; пустые части пропускаются.
 */
export function sellerLine(document) {
    return [
        document.sellerName,
        document.sellerInn ? `ИНН ${document.sellerInn}` : "",
        document.sellerKpp ? `КПП ${document.sellerKpp}` : ""
    ].filter((part) => part).join(", ");
}

/**
 * Заголовок вкладки с числом товаров: по нему видно, разобрался ли состав документа.
 */
export function productsHeader(view, count) {
    return count > 0
        ? `${view.LABELS.documentProducts} · ${count}`
        : view.LABELS.documentProducts;
}

/**
 * Разметка таблицы товаров: заголовок и строки с экранированием значений.
 * Пустое значение показывается прочерком, иначе строки выглядят как пустая таблица.
 */
export function productsHtml(products) {
    const cell = "padding:6px 8px;border-bottom:1px solid rgba(128,128,128,0.35);text-align:left;vertical-align:top";
    const head = ["Название", "GTIN", "Количество", "КИ"]
        .map((title) => `<th style="${cell};font-weight:600">${webix.template.escape(title)}</th>`)
        .join("");

    const rows = products
        .map((product) => `<tr>${[product.name, product.gtin, product.quantity, product.cis]
            .map((value) => `<td style="${cell}">${webix.template.escape(cellText(value))}</td>`)
            .join("")}</tr>`)
        .join("");

    return `<table style="width:100%;border-collapse:collapse"><thead><tr>${head}</tr></thead><tbody>${rows}</tbody></table>`;
}

function cellText(value) {
    const text = String(value ?? "").trim();
    return text.length > 0 ? text : "—";
}

function pretty(body) {
    if (!body)
        return "";

    if (typeof body !== "string")
        return JSON.stringify(body, null, 2);

    try {
        return JSON.stringify(JSON.parse(body), null, 2);
    } catch {
        return body;
    }
}

/**
 * Товары из тела УПД: True API кладёт их по-разному (body.products, products верхнего уровня),
 * поэтому ищем первый массив products на любой глубине. Коды маркировки — в product.cis.
 */
export function documentProducts(body) {
    const document = parseBody(body);

    if (!document)
        return [];

    return findProducts(document).map(normalizeProduct);
}

function parseBody(body) {
    if (!body)
        return null;

    if (typeof body === "object")
        return body;

    try {
        return JSON.parse(body);
    } catch {
        return null;
    }
}

function normalizeProduct(product) {
    const item = product && typeof product === "object" ? product : {};

    return {
        name: text(item.name),
        gtin: text(item.gtin),
        quantity: text(item.quantity),
        cis: text(item.cis ?? item.cisList)
    };
}

function text(value) {
    if (value === null || value === undefined)
        return "";

    if (Array.isArray(value))
        return value.map(text).filter((item) => item.length > 0).join(", ");

    return String(value);
}

function findProducts(value, depth = 0) {
    if (!value || typeof value !== "object" || depth > 6)
        return [];

    if (Array.isArray(value))
        return value;

    for (const [key, item] of Object.entries(value)) {
        if (key.toLowerCase() === "products" && Array.isArray(item))
            return item;

        const nested = findProducts(item, depth + 1);
        if (nested.length > 0)
            return nested;
    }

    return [];
}
