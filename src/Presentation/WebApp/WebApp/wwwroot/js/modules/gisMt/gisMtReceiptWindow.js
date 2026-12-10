import gisMtService from "../../services/gisMtService.js";
import { dateOnly, dateTime } from "./gisMtFormat.js";
import { loadOrganizations, organizationName } from "./gisMtOrganizations.js";
import { hideStage, infoHtml, openVetisWindow, showStage } from "../vetis/vetisWindow.js";

const WINDOW_ID = "gisMtReceiptWindow";
const BODY_ID = "gisMtReceiptBody";
const TABLE_ID = "gisMtReceiptLines";
const INFO_ID = "gisMtReceiptInfo";
const TOOLBAR_ID = "gisMtReceiptToolbar";
const SEND_ID = "gisMtReceiptSend";
const RETURN_ID = "gisMtReceiptReturn";
const FINISH_ID = "gisMtReceiptFinish";
const CHECK_STATUS_ID = "gisMtReceiptCheckStatus";

/**
 * Карточка акта списания — на весь экран, как входящие документы Ветис и ЭТрН.
 * Черновик отправляется кнопкой, акт с ошибкой возвращается в черновик, а принятый Честным
 * знаком, но не дописанный акт дописывается: коды уходят тем же путём, что и в фоновом проходе.
 */
export async function openGisMtReceiptWindow(view, row, onChanged) {
    let receipt;

    try {
        receipt = await gisMtService.receipt(row.documentId ?? row.id);
    } catch (error) {
        webix.message({ text: error.message, type: "error" });
        return;
    }

    await loadReceiptOrganizations(view);

    let busy = false;

    const dialog = openVetisWindow({
        id: WINDOW_ID,
        title: `${view.LABELS.receiptTitle} · ${dateTime(receipt.updatedAt ?? receipt.createdAt)}`,
        fill: true,
        canClose: () => !busy,
        body: {
            id: BODY_ID,
            rows: receiptRows(view, receipt, {
                onSend: () => send(),
                onReturn: () => returnToDraft(),
                onFinish: () => finish(),
                onCheck: () => checkStatus()
            })
        }
    });

    const table = $$(TABLE_ID);
    if (!table)
        return;

    table.parse((receipt.lines ?? []).map((line, index) => ({
        id: index + 1,
        name: line.name,
        expireDate: line.expireDate,
        cis: line.cis
    })));

    async function send() {
        if (busy)
            return;

        busy = true;
        dialog.disable();
        showStage(dialog, view.LABELS.receiptSending);

        let changed = false;
        try {
            const updated = await gisMtService.sendReceipt(receipt.id);
            changed = true;

            if (updated.status === "sent")
                webix.message(`${view.LABELS.receiptSent}: ${updated.gisMtDocumentId}`);
            else
                webix.message({ text: updated.error || view.LABELS.receiptNotSent, type: "error" });
        } catch (error) {
            webix.message({ text: error.message, type: "error" });
        } finally {
            busy = false;
            hideStage(dialog);
            await finish(changed);
        }
    }

    async function returnToDraft() {
        if (busy)
            return;

        // Подтверждение — отдельное модальное окно: Esc карточки на это время снимается.
        dialog.suspendEsc?.();
        const confirmed = await webix.confirm({
            title: view.LABELS.receiptReturnTitle,
            text: view.LABELS.receiptReturnQuestion,
            ok: view.LABELS.receiptReturn,
            cancel: "Отмена"
        }).then(() => true).catch(() => false);
        dialog.resumeEsc?.();

        if (!confirmed)
            return;

        busy = true;
        dialog.disable();
        showStage(dialog, view.LABELS.receiptReturnTitle);

        let changed = false;
        try {
            await gisMtService.returnReceipt(receipt.id);
            changed = true;
            webix.message(view.LABELS.receiptReturned);
        } catch (error) {
            webix.message({ text: error.message, type: "error" });
        } finally {
            busy = false;
            hideStage(dialog);
            await reload(changed);
        }
    }

    /**
     * Акт принят Честным знаком, но пометка «списана» не легла: дописываем без второй отправки.
     */
    async function finish() {
        if (busy)
            return;

        busy = true;
        dialog.disable();
        showStage(dialog, view.LABELS.receiptFinishing);

        let changed = false;
        try {
            await gisMtService.finishReceipt(receipt.id);
            changed = true;
            webix.message(view.LABELS.receiptFinished);
        } catch (error) {
            webix.message({ text: error.message, type: "error" });
        } finally {
            busy = false;
            hideStage(dialog);
            await reload(changed);
        }
    }

    /**
     * Немедленная проверка статуса обработки в ГИС МТ: не ждём минутного фонового прохода.
     */
    async function checkStatus() {
        if (busy)
            return;

        busy = true;
        dialog.disable();
        showStage(dialog, view.LABELS.receiptStatusChecking);

        let changed = false;
        try {
            await gisMtService.statusReceipt(receipt.id);
            changed = true;
            webix.message(view.LABELS.receiptStatusChecked);
        } catch (error) {
            webix.message({ text: error.message, type: "error" });
        } finally {
            busy = false;
            hideStage(dialog);
            await reload(changed);
        }
    }

    /**
     * Статус сменился — карточка пересобирается: панель действий зависит от статуса,
     * а раскладку Webix надёжнее собрать заново, чем менять на живом окне.
     */
    async function reload(changed) {
        if (!changed) {
            if ($$(WINDOW_ID))
                dialog.enable();

            return;
        }

        if (onChanged)
            await onChanged();

        $$(WINDOW_ID)?.close();
        await openGisMtReceiptWindow(view, row, onChanged);
    }
}

/**
 * Раскладка карточки: шапка, панель действий и таблица строк. Панель есть только у акта,
 * с которым можно что-то сделать. У таблицы gravity: иначе оставшуюся высоту делят панель
 * и таблица, и над строками остаётся пустая полоса на пол-окна.
 */
export function receiptRows(view, receipt, actions) {
    const rows = [
        {
            view: "template",
            id: INFO_ID,
            borderless: true,
            height: 220,
            template: infoHtml(receiptInfoLines(view, receipt))
        }
    ];

    const toolbar = receiptToolbar(view, receipt, actions);
    if (toolbar)
        rows.push(toolbar);

    rows.push({
        view: "datatable",
        id: TABLE_ID,
        gravity: 1,
        scroll: "y",
        select: "row",
        columns: receiptColumns(view)
    });

    return rows;
}

function receiptToolbar(view, receipt, actions) {
    if (receipt.status === "draft") {
        return toolbarWith({
            id: SEND_ID,
            value: view.LABELS.receiptSend,
            width: 230,
            css: "webix_primary",
            click: () => actions.onSend()
        });
    }

    if (receipt.status === "error") {
        return toolbarWith({
            id: RETURN_ID,
            value: view.LABELS.receiptReturn,
            width: 200,
            click: () => actions.onReturn()
        });
    }

    // Акт принят Честным знаком, но пометка не легла: остаётся дописать, отправлять нельзя.
    if (receipt.status === "sending" && receipt.gisMtDocumentId) {
        return toolbarWith({
            id: FINISH_ID,
            value: view.LABELS.receiptFinish,
            width: 200,
            click: () => actions.onFinish()
        });
    }

    // Отправленный акт: статус обработки в ГИС МТ можно проверить, не дожидаясь фонового прохода.
    if (receipt.status === "sent") {
        return toolbarWith({
            id: CHECK_STATUS_ID,
            value: view.LABELS.receiptStatusCheck,
            width: 200,
            click: () => actions.onCheck()
        });
    }

    return null;
}

function toolbarWith(button) {
    return {
        view: "toolbar",
        id: TOOLBAR_ID,
        elements: [{ view: "button", ...button }, {}]
    };
}

/**
 * Колонки строк акта: название товара, срок годности и КИ. sGTIN и GTIN повторяют КИ
 * и только занимают место. Шаблон с экранированием обязателен: Webix рисует значение
 * как разметку, а в КИ встречаются «&», «<» и «>».
 */
export function receiptColumns(view) {
    return [
        {
            id: "name",
            header: view.LABELS.markName,
            fillspace: true,
            template: (line) => escapeText(line.name)
        },
        {
            id: "expireDate",
            header: view.LABELS.expireDate,
            width: 130,
            template: (line) => dateOnly(line.expireDate)
        },
        {
            id: "cis",
            header: view.LABELS.cis,
            fillspace: true,
            template: (line) => escapeText(line.cis)
        }
    ];
}

export function receiptInfoLines(view, receipt) {
    return [
        [view.LABELS.documentStatus, receipt.statusLabel],
        [view.LABELS.gisMtStatus, receipt.gisMtStatusLabel],
        [view.LABELS.gisMtStatusText, receipt.gisMtStatusText],
        [view.LABELS.organization, organizationCaption(view, receipt.organisationInn)],
        [view.LABELS.productGroup, receipt.productGroupName || receipt.productGroup],
        [view.LABELS.receiptDocument, receipt.gisMtDocumentId],
        [view.LABELS.documentMarks, String((receipt.lines ?? []).length)],
        [view.LABELS.requestError, receipt.error]
    ];
}

async function loadReceiptOrganizations(view) {
    try {
        await loadOrganizations(view);
    } catch {
        // Карточка открывается и без справочника: в шапке остаётся ИНН.
    }
}

function organizationCaption(view, inn) {
    const name = organizationName(view, inn);
    if (!name || name === inn)
        return inn ?? "";

    return `${name} (${inn})`;
}

function escapeText(value) {
    return webix.template.escape(String(value ?? ""));
}
