import gisMtService from "../../services/gisMtService.js";
import { dateTime } from "./gisMtFormat.js";
import { fillOrganizations, organizationLabel } from "./gisMtOrganizations.js";
import { openGisMtDocumentWindow } from "./gisMtDocumentWindow.js";
import { openGisMtReceiptWindow } from "./gisMtReceiptWindow.js";
import { VetisPagedTable } from "../vetis/vetisPagedTable.js";
import { ALL_FILTER_VALUE, fillDependentSelect, filterValue } from "../../utils/organizationFilter.js";

const TABLE_ID = "gisMtDocumentsTable";
const AWAITING_GIS = "awaiting_gis";

export function documentCursor(bookmark) {
    if (!bookmark)
        return { before: "", beforeNumber: "" };

    try {
        const parsed = JSON.parse(bookmark);
        return {
            before: String(parsed.before || ""),
            beforeNumber: String(parsed.beforeNumber || "")
        };
    } catch {
        return { before: "", beforeNumber: "" };
    }
}

export function documentBookmark(rows, hasMore) {
    if (!hasMore || !rows?.length)
        return "";

    const last = rows[rows.length - 1];
    // Дата документа на экране может быть старше загрузки: курсор идёт по времени загрузки.
    return JSON.stringify({ before: last.loadedAt || last.date, beforeNumber: last.number });
}

function displayDocument(row, index) {
    return {
        id: row.id || index + 1,
        kind: row.kind === "receipt" ? "Акт списания" : "УПД",
        organisationInn: row.organisationInn,
        number: row.number,
        date: dateTime(row.date),
        status: row.statusLabel || row.status,
        // В списке отбора id — код: у акта на экране «Отправлен», а в базе лежит sent.
        statusCode: String(row.status ?? "").trim(),
        gisMtStatus: row.gisMtStatusLabel || "",
        marksCount: row.marksCount,
        productGroupName: row.productGroupName || row.productGroup
    };
}

export async function fetchDocuments(filters, bookmark = "") {
    const cursor = documentCursor(bookmark);
    const page = await gisMtService.documents(filters, cursor.before, cursor.beforeNumber);
    const rows = Array.isArray(page) ? page : (page?.rows ?? []);
    const hasMore = !Array.isArray(page) && Boolean(page?.hasMore);

    return {
        rows: rows.map(displayDocument),
        bookmark: documentBookmark(rows, hasMore),
        hasMore
    };
}

export function documentsBody(view) {
    view._documentsTable = new VetisPagedTable({
        id: TABLE_ID,
        fetchPage: (filters, bookmark) => fetchDocuments(filters, bookmark),
        onOpen: (row) => {
            if (!row)
                return;

            if (row.kind === "Акт списания")
                openGisMtReceiptWindow(view, row, () => loadDocuments(view));
            else
                openGisMtDocumentWindow(view, row);
        },
        onPage: (page, meta) => fillDocumentStatuses(view, page?.rows, meta),
        bookmark: true
    });

    return {
        rows: [
            {
                padding: { left: 10, right: 10, top: 10 },
                cols: [
                    {
                        view: "button",
                        value: view.LABELS.refresh,
                        width: 110,
                        click: () => loadDocuments(view)
                    },
                    // Подпись поля начинается сразу от края кнопки: пустой вид задаёт отступ между ними.
                    { view: "spacer", width: 10 },
                    {
                        view: "richselect",
                        id: view.NAMES.documentsInn,
                        label: view.LABELS.organization,
                        labelWidth: 100,
                        width: 340,
                        options: [],
                        on: {
                            onChange: () => loadDocuments(view)
                        }
                    },
                    {
                        view: "richselect",
                        id: view.NAMES.documentsStatus,
                        label: view.LABELS.documentStatus,
                        labelWidth: 60,
                        width: 240,
                        value: ALL_FILTER_VALUE,
                        options: [
                            { id: ALL_FILTER_VALUE, value: view.LABELS.allStatuses },
                            { id: AWAITING_GIS, value: view.LABELS.awaitingGisStatus }
                        ],
                        on: {
                            onChange: () => loadDocuments(view)
                        }
                    },
                    {}
                ]
            },
            view._documentsTable.config([
                { id: "kind", header: view.LABELS.documentKind, width: 100 },
                { id: "organisationInn", header: view.LABELS.organization, width: 260, template: (row) => organizationLabel(view, row.organisationInn) },
                { id: "number", header: view.LABELS.documentNumber, width: 320 },
                { id: "date", header: view.LABELS.documentDate, width: 140 },
                { id: "status", header: view.LABELS.documentStatus, width: 160 },
                { id: "gisMtStatus", header: view.LABELS.gisMtStatus, width: 180 },
                { id: "marksCount", header: view.LABELS.documentMarks, width: 80 },
                { id: "productGroupName", header: view.LABELS.productGroup, fillspace: true }
            ])
        ],
        on: {
            onShow: () => loadDocuments(view)
        }
    };
}

export async function loadDocuments(view) {
    const organizationInn = await fillOrganizations(view, view.NAMES.documentsInn, view.LABELS.allOrganizations);
    // У другой организации другие статусы: прежний отбор и список к ней не относятся.
    if (view._documentsOrganizationInn !== undefined && view._documentsOrganizationInn !== organizationInn)
        resetDocumentStatus(view);

    view._documentsOrganizationInn = organizationInn;

    return view._documentsTable?.reload({
        organizationInn,
        status: filterValue(view.NAMES.documentsStatus)
    });
}

function resetDocumentStatus(view) {
    view._documentStatusOptions = [];
    fillDependentSelect(view.NAMES.documentsStatus, [
        { id: ALL_FILTER_VALUE, value: view.LABELS.allStatuses },
        { id: AWAITING_GIS, value: view.LABELS.awaitingGisStatus }
    ], { keep: ALL_FILTER_VALUE });
}

function fillDocumentStatuses(view, rows, meta) {
    const unfiltered = !String(meta?.filters?.status ?? "");
    // Страница с выбранным статусом содержит только его: список, собранный без отбора, не заменяем.
    const previous = meta?.fromStart && unfiltered ? [] : (view._documentStatusOptions ?? []);
    const options = documentStatusOptions(
        rows,
        previous,
        view.LABELS.allStatuses,
        view.LABELS.awaitingGisStatus);

    view._documentStatusOptions = options.filter((option) => option.id !== ALL_FILTER_VALUE);
    fillDependentSelect(view.NAMES.documentsStatus, options, {
        keep: String($$(view.NAMES.documentsStatus)?.getValue() ?? "")
    });
}

function documentStatusOptions(rows, previous, allLabel, awaitingLabel) {
    // Пункт ожидания есть всегда: строки страницы не содержат такой статус, его ставит отбор.
    const statuses = new Map([[AWAITING_GIS, awaitingLabel]]);

    for (const option of previous ?? []) {
        const id = String(option?.id ?? "");
        if (!id || id === ALL_FILTER_VALUE || statuses.has(id))
            continue;

        statuses.set(id, option.value);
    }

    for (const row of rows ?? []) {
        const id = String(row?.statusCode ?? "").trim();
        if (!id || statuses.has(id))
            continue;

        statuses.set(id, String(row.status || id));
    }

    return [
        { id: ALL_FILTER_VALUE, value: allLabel },
        ...[...statuses].map(([id, value]) => ({ id, value }))
    ];
}
