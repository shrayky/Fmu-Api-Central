import gisMtService from "../../services/gisMtService.js";
import { dateTime } from "./gisMtFormat.js";
import { fillOrganizations, organizationLabel } from "./gisMtOrganizations.js";
import { ALL_FILTER_VALUE } from "../../utils/organizationFilter.js";
import { VetisPagedTable } from "../vetis/vetisPagedTable.js";
import { openGisMtRequestWindow } from "./gisMtRequestWindow.js";

export function requestsBody(view) {
    view._requestsTable = new VetisPagedTable({
        id: "gisMtRequestsTable",
        fetchPage: (filters, skip, limit) => gisMtService.requests(filters, skip, limit),
        onOpen: (row) => openGisMtRequestWindow(view, row)
    });

    return {
        rows: [
            {
                view: "toolbar",
                elements: [
                    {
                        view: "button",
                        value: view.LABELS.refresh,
                        width: 110,
                        click: () => loadRequests(view)
                    },
                    {
                        view: "richselect",
                        id: view.NAMES.requestsInn,
                        width: 340,
                        value: ALL_FILTER_VALUE,
                        options: [{ id: ALL_FILTER_VALUE, value: view.LABELS.allOrganizations }],
                        on: {
                            onChange: () => loadRequests(view)
                        }
                    },
                    {}
                ]
            },
            view._requestsTable.config([
                { id: "createdAt", header: view.LABELS.requestWhen, width: 140, template: (row) => dateTime(row.createdAt) },
                { id: "method", header: view.LABELS.requestMethod, width: 210 },
                { id: "state", header: view.LABELS.requestState, width: 130, template: (row) => requestState(view, row) },
                { id: "parameters", header: view.LABELS.requestParameters, fillspace: true, template: (row) => webix.template.escape(row.parameters) },
                { id: "organisationInn", header: view.LABELS.organization, width: 260, template: (row) => organizationLabel(view, row.organisationInn) }
            ])
        ],
        // Журнал пополняется фоновыми проходами и отправкой актов: без перезапроса вкладка показывает старый срез.
        on: {
            onShow: () => loadRequests(view)
        }
    };
}

export async function loadRequests(view) {
    const organizationInn = await fillOrganizations(view, view.NAMES.requestsInn, view.LABELS.allOrganizations);

    return view._requestsTable.reload(organizationInn ? { organizationInn } : {});
}

function requestState(view, row) {
    const text = row.completed ? view.LABELS.requestOk : view.LABELS.requestFailed;
    if (!row.error)
        return text;

    return `<span class="vetis-request-error" title="${webix.template.escape(row.error)}">${text}</span>`;
}
