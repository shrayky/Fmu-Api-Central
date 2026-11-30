import { dateTime } from "./gisMtFormat.js";
import { loadOrganizations, organizationLabel } from "./gisMtOrganizations.js";
import { pollingManager } from "../../services/PollingManager.js";
import gisMtService from "../../services/gisMtService.js";

const TABLE_ID = "gisMtJobsTable";
const POLLING_ID = "gisMtJobs";
const REFRESH_MS = 3000;

const PHASE_CSS = {
    Running: "gismt-job-running",
    Success: "gismt-job-success",
    Failed: "gismt-job-failed",
    NoToken: "gismt-job-notoken"
};

export function jobsBody(view) {
    return {
        rows: [
            {
                view: "datatable",
                id: TABLE_ID,
                scroll: "y",
                select: "row",
                columns: [
                    { id: "inn", header: view.LABELS.organization, width: 260, template: (row) => organizationLabel(view, row.inn) },
                    { id: "title", header: view.LABELS.jobKind, width: 200 },
                    { id: "state", header: view.LABELS.jobState, fillspace: true },
                    { id: "at", header: view.LABELS.jobAt, width: 140 },
                    { id: "nextAt", header: view.LABELS.jobNext, width: 160, template: (row) => dateTime(row.nextAt) }
                ]
            }
        ],
        on: {
            onShow: () => loadJobs(view)
        }
    };
}

/**
 * Строка таблицы: текст состояния приходит с сервера готовым («Выполняется с 12:47: …»),
 * здесь только экранирование и подсветка фазы.
 */
export function jobRow(row) {
    const phase = String(row?.phase ?? "");
    const state = String(row?.state ?? "").trim() || "Успешно";
    const css = PHASE_CSS[phase] ?? "gismt-job-success";

    return {
        id: `${row?.inn}-${row?.kind}`,
        inn: row?.inn,
        title: row?.title,
        state: `<span class="gismt-job ${css}">${escapeHtml(state)}</span>`,
        at: dateTime(row?.at),
        nextAt: row?.nextAt
    };
}

export function startJobsWatch(view) {
    pollingManager.register(POLLING_ID, () => loadJobs(view), REFRESH_MS, { autoStart: true });
}

export function stopJobsWatch() {
    pollingManager.unregister(POLLING_ID);
}

export async function loadJobs(view) {
    const table = $$(TABLE_ID);
    if (!table)
        return;

    try {
        await loadOrganizations(view);
        const rows = await gisMtService.jobs();
        table.clearAll();
        table.parse((rows ?? []).map(jobRow));
    } catch (error) {
        console.error("ГИС МТ: не удалось обновить фоновые задачи", error);
    }
}

function escapeHtml(value) {
    return String(value ?? "")
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;")
        .replaceAll(">", "&gt;")
        .replaceAll("\"", "&quot;");
}
