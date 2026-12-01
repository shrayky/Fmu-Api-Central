import { CheckBox, Number as NumberField } from "../../utils/ui.js";
import { copyText } from "../../utils/copyText.js";
import organizationService from "../../services/organizationService.js";

export function tokenStatusText(received, expired) {
    if (!received)
        return "Токен не получен";

    const until = tokenUntil(expired);
    return until ? `Получен, до ${until}` : "Получен, до";
}

export function markingBody(view, groups, trueApi = {}, token = {}, settings = {}) {
    return {
        id: view.NAMES.trueApiTab,
        rows: [
            {
                view: "tabview",
                id: view.NAMES.markingTabs,
                gravity: 1,
                cells: [
                    {
                        header: view.LABELS.connectionTab,
                        body: connectionBody(view, trueApi, token, settings)
                    },
                    {
                        header: view.LABELS.enterprisesTab,
                        body: groupsTable(view, groups)
                    }
                ]
            }
        ]
    };
}

function connectionBody(view, trueApi, token, settings) {
    const enabled = !!trueApi.enable;

    return {
        padding: 10,
        rows: [
            {
                padding: { left: 20 },
                rows: [
                    CheckBox(view.LABELS.trueApiEnable, view.NAMES.enable, {
                        value: enabled,
                        on: {
                            onChange: (value) => setTokenButtonEnabled(view, value)
                        }
                    }),
                    {
                        cols: [
                            {
                                view: "button",
                                value: view.LABELS.LoadToken,
                                id: view.NAMES.loadToken,
                                width: 200,
                                disabled: !enabled,
                                click: () => loadToken(view)
                            },

                            {
                                view: "template",
                                id: view.NAMES.trueApiTokenStatus,
                                borderless: true,
                                autoheight: true,
                                template: tokenStatusHtml(token.received, token.expired)
                            },

                            {}
                        ]
                    }
                ]
            },
            settingsBody(view, settings, enabled)
        ]
    };
}

/**
 * Читает настройки ГИС МТ с формы организации: расписание списания и остатков, интервалы и сроки.
 */
export function gisMtSettings(view) {
    return {
        loadDocuments: !!controlValue(view.NAMES.gisMtLoadDocuments),
        autoWriteOff: !!controlValue(view.NAMES.gisMtAutoWriteOff),
        sendWriteOff: !!controlValue(view.NAMES.gisMtSendWriteOff),
        writeOffTime: clockValue(controlValue(view.NAMES.gisMtWriteOffTime), "05:00"),
        stockLoadTime: clockValue(controlValue(view.NAMES.gisMtStockLoadTime), "01:00"),
        documentsPollIntervalMinutes: numberValue(view.NAMES.gisMtDocumentsPollInterval, 10),
        documentsSyncDays: numberValue(view.NAMES.gisMtDocumentsSyncDays, 1),
        markRetentionDays: numberValue(view.NAMES.gisMtMarkRetentionDays, 365)
    };
}

function settingsBody(view, settings, enabled) {
    return {
        padding: { left: 20 },
        rows: [
            CheckBox(view.LABELS.gisMtLoadDocuments, view.NAMES.gisMtLoadDocuments, {
                value: settings.loadDocuments !== false
            }),
            CheckBox(view.LABELS.gisMtAutoWriteOff, view.NAMES.gisMtAutoWriteOff, {
                value: !!settings.autoWriteOff
            }),
            CheckBox(view.LABELS.gisMtSendWriteOff, view.NAMES.gisMtSendWriteOff, {
                value: !!settings.sendWriteOff
            }),
            // Поле фиксированной ширины стоит в cols с пустой колонкой: в rows оно сжимает всю форму.
            { cols: [clockField(view.LABELS.gisMtWriteOffTime, view.NAMES.gisMtWriteOffTime, settings.writeOffTime || "05:00"), {}] },
            { cols: [clockField(view.LABELS.gisMtStockLoadTime, view.NAMES.gisMtStockLoadTime, settings.stockLoadTime || "01:00"), {}] },
            NumberField(view.LABELS.gisMtDocumentsPollInterval, view.NAMES.gisMtDocumentsPollInterval,
                positive(settings.documentsPollIntervalMinutes, 10)),
            NumberField(view.LABELS.gisMtDocumentsSyncDays, view.NAMES.gisMtDocumentsSyncDays,
                positive(settings.documentsSyncDays, 1)),
            NumberField(view.LABELS.gisMtMarkRetentionDays, view.NAMES.gisMtMarkRetentionDays,
                positive(settings.markRetentionDays, 365)),
            {
                cols: [
                    {
                        view: "button",
                        value: view.LABELS.syncMods,
                        id: view.NAMES.syncMods,
                        width: 240,
                        disabled: !enabled,
                        click: () => syncMods(view)
                    },
                    {}
                ]
            }
        ]
    };
}

function clockField(label, id, value) {
    return {
        view: "datepicker",
        type: "time",
        id,
        label,
        labelPosition: "top",
        editable: true,
        format: "%H:%i",
        width: 240,
        value: toTime(value),
        suggest: {
            type: "calendar",
            body: {
                type: "time",
                calendarTime: "%H:%i"
            }
        }
    };
}

/**
 * Значение datepicker — Date, как у полей Ветис: строковое значение ломает разбор даты в Webix.
 */
export function toTime(value) {
    const match = /^(\d{1,2}):(\d{2})$/.exec(String(value || "").trim());
    const hours = match ? Number(match[1]) : 0;
    const minutes = match ? Number(match[2]) : 0;

    return new Date(2000, 0, 1, hours, minutes, 0);
}

function positive(value, fallback) {
    return Number(value) > 0 ? Number(value) : fallback;
}

function controlValue(id) {
    const control = $$(id);
    return control ? control.getValue() : null;
}

function numberValue(id, fallback) {
    const value = Number(controlValue(id));
    return value > 0 ? value : fallback;
}

function clockValue(value, fallback) {
    if (value instanceof Date) {
        const hours = String(value.getHours()).padStart(2, "0");
        const minutes = String(value.getMinutes()).padStart(2, "0");
        return `${hours}:${minutes}`;
    }

    const match = /^(\d{1,2}):(\d{2})$/.exec(String(value || "").trim());
    if (!match)
        return fallback;

    const hours = Number(match[1]);
    const minutes = Number(match[2]);
    if (hours > 23 || minutes > 59)
        return fallback;

    return `${String(hours).padStart(2, "0")}:${String(minutes).padStart(2, "0")}`;
}

function showTokenStatus(view, received, expired) {
    const status = $$(view.NAMES.trueApiTokenStatus);
    if (!status)
        return;

    status.setHTML(tokenStatusHtml(received, expired));
}

function tokenStatusHtml(received, expired) {
    const color = received ? "inherit" : "#95A5A6";
    return `<div style="color:${color};white-space:normal;">${tokenStatusText(received, expired)}</div>`;
}

function tokenUntil(expired) {
    if (!expired)
        return "";

    const date = new Date(expired);
    if (Number.isNaN(date.getTime()))
        return "";

    return date.toLocaleString("ru-RU", {
        day: "2-digit",
        month: "2-digit",
        year: "numeric",
        hour: "2-digit",
        minute: "2-digit"
    });
}

function setTokenButtonEnabled(view, enabled) {
    for (const id of [view.NAMES.loadToken, view.NAMES.syncMods]) {
        const button = $$(id);
        if (!button)
            continue;

        if (enabled)
            button.enable();
        else
            button.disable();
    }
}

/** Берёт сохранённую карточку: ФИАС и группы с формы ещё не в базе. */
async function syncMods(view) {
    if (!view.elementId) {
        webix.message({ text: view.LABELS.saveFirst, type: "error" });
        return;
    }

    const button = $$(view.NAMES.syncMods);
    if (button)
        button.disable();

    try {
        const data = await organizationService.syncMods(view.elementId);
        const added = Number(data?.added ?? data?.Added ?? 0);
        const skipped = Number(data?.skipped ?? data?.Skipped ?? 0);
        webix.message(`Добавлено ${added}, уже были ${skipped}`);

        const errors = data?.errors ?? data?.Errors ?? [];
        if (errors.length)
            webix.message({ text: errors.join("; "), type: "error" });
    } catch (error) {
        const message = error.message || "Ошибка синхронизации МОД";
        if (String(message).includes("Не найдена")) {
            webix.message({ text: view.LABELS.saveFirst, type: "error" });
            return;
        }

        webix.message({ text: message, type: "error" });
    } finally {
        setTokenButtonEnabled(view, !!$$(view.NAMES.enable)?.getValue());
    }
}

async function loadToken(view) {
    const inn = String($$(view.NAMES.inn).getValue() || "").trim();
    if (!inn) {
        webix.message({ text: view.LABELS.invalidInnMessage, type: "error" });
        return;
    }

    const button = $$(view.NAMES.loadToken);
    if (button)
        button.disable();

    try {
        const data = await organizationService.getToken(inn);
        const token = data.token ?? data.Token ?? "";
        if (!token) {
            webix.message({ text: "Токен не получен", type: "error" });
            return;
        }

        showTokenStatus(view, true, data.expired ?? data.Expired);
        await copyText(token);
        webix.message("Токен получен и скопирован в буфер обмена");
    } catch (error) {
        const message = error.message || "Ошибка при получении токена";
        if (String(message).includes("Не найдена организация")) {
            webix.message({ text: view.LABELS.saveFirst, type: "error" });
            return;
        }

        webix.message({ text: message, type: "error" });
    } finally {
        setTokenButtonEnabled(view, !!$$(view.NAMES.enable).getValue());
    }
}

function groupsTable(view, groups) {
    return {
        view: "datatable",
        id: view.NAMES.gisMtGroupsTable,
        gravity: 1,
        scroll: "y",
        select: "row",
        columns: [
            { id: "code", header: view.LABELS.gisMtGroupCode, width: 80, sort: "int" },
            { id: "groupName", header: view.LABELS.gisMtGroupName, fillspace: true, sort: "string" }
        ],
        data: (groups || []).map((item, index) => ({
            id: item.name || item.code || index + 1,
            code: item.code,
            groupName: item.groupName || ""
        }))
    };
}
