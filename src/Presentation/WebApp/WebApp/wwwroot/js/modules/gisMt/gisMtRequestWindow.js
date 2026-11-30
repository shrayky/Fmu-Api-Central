import gisMtService from "../../services/gisMtService.js";
import { dateTime } from "./gisMtFormat.js";
import { infoTemplate, openVetisWindow } from "../vetis/vetisWindow.js";

/**
 * Карточка запроса ГИС МТ — как журнал Ветис и ЭТрН:
 * строки сведений сверху, тела запроса и ответа двумя панелями JSON.
 */
export async function openGisMtRequestWindow(view, row) {
    let request;

    try {
        request = await gisMtService.request(row.id);
    } catch (error) {
        webix.message({ text: error.message, type: "error" });
        return;
    }

    openVetisWindow({
        id: "gisMtRequestWindow",
        title: `${request.method} · ${dateTime(request.createdAt)}`,
        width: 1400,
        height: 720,
        body: {
            rows: [
                infoTemplate([
                    [view.LABELS.requestMethod, request.method],
                    [view.LABELS.requestParameters, request.parameters],
                    [view.LABELS.organizationInn, request.organisationInn],
                    [view.LABELS.requestState, request.completed ? view.LABELS.requestOk : view.LABELS.requestFailed],
                    [view.LABELS.requestError, request.error]
                ], 140),
                {
                    cols: [
                        jsonPane(view.LABELS.requestBody, request.requestBody),
                        { view: "resizer" },
                        jsonPane(view.LABELS.responseBody, request.responseBody)
                    ]
                }
            ]
        }
    });
}

function jsonPane(title, json) {
    return {
        rows: [
            { view: "template", type: "header", template: title },
            { view: "monaco", language: "json", readOnly: true, value: json }
        ]
    };
}
