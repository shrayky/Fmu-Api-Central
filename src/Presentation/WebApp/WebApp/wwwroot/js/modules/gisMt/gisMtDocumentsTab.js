import gisMtService from "../../services/gisMtService.js";
import { dateTime } from "./gisMtFormat.js";
import { fillOrganizations } from "./gisMtOrganizations.js";
import { openGisMtDocumentWindow } from "./gisMtDocumentWindow.js";
import { openGisMtReceiptWindow } from "./gisMtReceiptWindow.js";
import { VetisPagedTable } from "../vetis/vetisPagedTable.js";

const TABLE_ID = "gisMtDocumentsTable";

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
        number: row.number,
        date: dateTime(row.date),
        status: row.statusLabel || row.status,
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
                        view: "text",
                        id: view.NAMES.documentsStatus,
                        label: view.LABELS.documentStatus,
                        labelWidth: 60,
                        clear: true,
                        width: 240,
                        on: {
                            onTimedKeyPress: () => loadDocuments(view)
                        }
                    },
                    {}
                ]
            },
            view._documentsTable.config([
                { id: "kind", header: view.LABELS.documentKind, width: 100 },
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
    const status = String($$(view.NAMES.documentsStatus)?.getValue() || "").trim();

    return view._documentsTable?.reload({ organizationInn, status });
}
