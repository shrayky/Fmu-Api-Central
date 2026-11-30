import gisMtService from "../../services/gisMtService.js";
import { filterValue } from "../../utils/organizationFilter.js";
import { openReport } from "../reports/reportWindow.js";
import { infoHtml, openVetisWindow } from "../vetis/vetisWindow.js";
import { dateTime } from "./gisMtFormat.js";
import { loadOrganizations } from "./gisMtOrganizations.js";
import {
    expiredReportAction,
    markColumns,
    markRows,
    pageLabel,
    reportHeaderLines,
    summaryColumns,
    summaryRows
} from "./gisMtExpiredReport.js";

const WINDOW_ID = "gisMtExpiredReportWindow";
const HEADER_ID = "gisMtExpiredReportHeader";
const STATUS_ID = "gisMtExpiredReportStatus";
const CONTENT_ID = "gisMtExpiredReportContent";
const GROUPS_ID = "gisMtExpiredReportGroups";
const MARKS_ID = "gisMtExpiredReportMarks";
const PAGE_ID = "gisMtExpiredReportPage";
const PDF_ID = "gisMtExpiredReportPdf";
const CSV_ID = "gisMtExpiredReportCsv";
const CANCEL_ID = "gisMtExpiredReportCancel";
const PREV_ID = "gisMtExpiredReportPrev";
const NEXT_ID = "gisMtExpiredReportNext";
const PAGE_SIZE = 50;

let shortRequest = null;

export function openExpiredReport(view, id) {
    const action = expiredReportAction(id);
    if (!action)
        return;

    if (action.kind === "totals") {
        openShortReport(view);
        return;
    }

    openFullReport(view);
}

async function openShortReport(view) {
    shortRequest?.abort();
    const request = new AbortController();
    shortRequest = request;

    const labels = view.LABELS;
    const organizationInn = filterValue(view.NAMES.marksInn);
    const productGroup = filterValue(view.NAMES.marksGroup);
    const organizationText = selectText(view.NAMES.marksInn, labels.allOrganizations);
    const groupText = selectText(view.NAMES.marksGroup, labels.allGroups);
    const formedAt = dateTime(new Date());

    try {
        const rows = await gisMtService.expiredReport({
            organizationInn,
            productGroup
        }, "totals", request.signal);
        if (request.signal.aborted || shortRequest !== request)
            return;

        const organizations = await loadOrganizations(view);
        if (request.signal.aborted || shortRequest !== request)
            return;

        openReport({
            title: labels.reportShort,
            headerLines: reportHeaderLines(labels.reportShort, formedAt, organizationText, groupText),
            columns: summaryColumns(labels),
            rows: summaryRows(rows, organizations),
            filename: "gismt-expired-totals"
        });
    } catch (error) {
        if (request.signal.aborted || shortRequest !== request)
            return;

        webix.message({ type: "error", text: error.message });
    }
}

/**
 * Полный отчёт. Пока запрос идёт, Esc и «Отмена» его обрывают: таблица из всех марок вешает вкладку.
 */
function openFullReport(view) {
    const labels = view.LABELS;
    const title = labels.reportFull;
    const organizationInn = filterValue(view.NAMES.marksInn);
    const productGroup = filterValue(view.NAMES.marksGroup);
    const organizationText = selectText(view.NAMES.marksInn, labels.allOrganizations);
    const groupText = selectText(view.NAMES.marksGroup, labels.allGroups);
    const formedAt = dateTime(new Date());
    let request = null;
    let loading = false;
    let openedGroup = null;
    let skip = 0;
    let organizations = [];
    let headerLines = reportHeaderLines(title, formedAt, organizationText, groupText);

    const abort = () => {
        request?.abort();
        request = null;
    };

    openVetisWindow({
        id: WINDOW_ID,
        title,
        fill: true,
        canClose: () => {
            if (loading)
                abort();
            return true;
        },
        body: {
            rows: [
                {
                    view: "template",
                    id: HEADER_ID,
                    height: 110,
                    borderless: true,
                    template: infoHtml(headerLines)
                },
                {
                    view: "template",
                    id: STATUS_ID,
                    hidden: true,
                    borderless: true,
                    template: `<div style="padding:24px">${webix.template.escape(labels.reportForming)}</div>`
                },
                { id: CONTENT_ID, rows: groupRows(labels) },
                {
                    cols: [
                        {
                            view: "button",
                            id: PDF_ID,
                            value: labels.reportPdf,
                            width: 120,
                            disabled: true,
                            click: () => saveGroup("pdf")
                        },
                        {
                            view: "button",
                            id: CSV_ID,
                            value: labels.reportCsv,
                            width: 120,
                            disabled: true,
                            click: () => saveGroup("csv")
                        },
                        {},
                        {
                            view: "button",
                            id: CANCEL_ID,
                            value: labels.reportCancel,
                            width: 140,
                            hidden: true,
                            click: () => {
                                abort();
                                $$(WINDOW_ID)?.close();
                            }
                        }
                    ]
                }
            ]
        }
    });

    $$(GROUPS_ID)?.attachEvent("onItemClick", (rowId) => openGroup(rowId));
    $$(PREV_ID)?.attachEvent("onItemClick", () => turn(-1));
    $$(NEXT_ID)?.attachEvent("onItemClick", () => turn(1));
    loadGroups();

    function alive() {
        return Boolean($$(WINDOW_ID));
    }

    function setLoading(on) {
        loading = on;
        if (!alive())
            return;

        if (on) {
            $$(STATUS_ID)?.show();
            $$(CONTENT_ID)?.hide();
            $$(CANCEL_ID)?.show();
            $$(PDF_ID)?.hide();
            $$(CSV_ID)?.hide();
            return;
        }

        $$(STATUS_ID)?.hide();
        $$(CONTENT_ID)?.show();
        $$(CANCEL_ID)?.hide();
        $$(PDF_ID)?.show();
        $$(CSV_ID)?.show();
        if (openedGroup) {
            $$(PDF_ID)?.enable();
            $$(CSV_ID)?.enable();
        } else {
            $$(PDF_ID)?.disable();
            $$(CSV_ID)?.disable();
        }
    }

    async function run(work) {
        abort();
        request = new AbortController();
        const signal = request.signal;
        setLoading(true);
        try {
            const value = await work(signal);
            if (signal.aborted || !alive())
                return null;

            setLoading(false);
            return value;
        } catch (error) {
            if (signal.aborted || !alive())
                return null;

            setLoading(false);
            webix.message({ type: "error", text: error.message });
            return null;
        }
    }

    function showHeader(total) {
        headerLines = reportHeaderLines(title, formedAt, organizationText, groupText, total);
        const header = $$(HEADER_ID);
        if (!header)
            return;

        header.define("template", infoHtml(headerLines));
        header.refresh();
    }

    async function loadGroups() {
        const rows = await run((signal) => gisMtService.expiredReport({
            organizationInn,
            productGroup
        }, "totals", signal));
        if (!rows)
            return;

        organizations = await loadOrganizations(view);
        const totals = summaryRows(rows, organizations);
        showHeader(totals.reduce((sum, row) => sum + Number(row.count || 0), 0));
        const table = $$(GROUPS_ID);
        table?.clearAll();
        table?.parse(totals);
    }

    async function openGroup(rowId) {
        const item = $$(GROUPS_ID)?.getItem(rowId);
        if (!item)
            return;

        openedGroup = {
            inn: item.organisationInn,
            group: item.productGroupId,
            organization: item.organization,
            productGroup: item.productGroup
        };
        skip = 0;
        await loadGroupPage();
    }

    async function loadGroupPage() {
        if (!openedGroup)
            return;

        const page = await run((signal) => gisMtService.expiredReportPage({
            organizationInn: openedGroup.inn,
            productGroup: openedGroup.group
        }, skip, PAGE_SIZE, signal));
        if (!page)
            return;

        const table = $$(MARKS_ID);
        table?.clearAll();
        table?.parse(markRows(page.rows, organizations));
        const label = $$(PAGE_ID);
        if (label) {
            label.define("template", pageLabel(page.skip ?? skip, (page.rows || []).length, page.total || 0));
            label.refresh();
        }

        if (skip <= 0)
            $$(PREV_ID)?.disable();
        else
            $$(PREV_ID)?.enable();

        if (page.hasMore)
            $$(NEXT_ID)?.enable();
        else
            $$(NEXT_ID)?.disable();
    }

    async function turn(direction) {
        const next = skip + direction * PAGE_SIZE;
        if (next < 0)
            return;

        skip = next;
        await loadGroupPage();
    }

    async function saveGroup(format) {
        if (!openedGroup)
            return;

        const file = await run((signal) => gisMtService.expiredReportFile({
            organizationInn: openedGroup.inn,
            productGroup: openedGroup.group,
            organizationName: openedGroup.organization,
            groupName: openedGroup.productGroup,
            formedAt
        }, format, signal));
        if (!file?.blob)
            return;

        const url = URL.createObjectURL(file.blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = file.fileName || (format === "pdf" ? "gismt-expired.pdf" : "gismt-expired.csv");
        link.click();
        URL.revokeObjectURL(url);
    }
}

function selectText(id, fallback) {
    const text = String($$(id)?.getText?.() || "").trim();
    return text || fallback;
}

function groupRows(labels) {
    return [
        {
            view: "datatable",
            id: GROUPS_ID,
            height: 220,
            select: true,
            columns: summaryColumns(labels)
        },
        {
            cols: [
                { view: "template", id: PAGE_ID, borderless: true, template: "" },
                { view: "button", id: PREV_ID, value: "Назад", width: 120, disabled: true },
                { view: "button", id: NEXT_ID, value: "Дальше", width: 120, disabled: true },
                {}
            ]
        },
        {
            view: "datatable",
            id: MARKS_ID,
            columns: markColumns(labels),
            data: []
        }
    ];
}
