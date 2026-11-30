import { Number } from "../../utils/ui.js";

const labels = {
    interval: "Интервал обновления товарных групп (минуты)",
    retention: "Хранить успешные запросы, дней",
    failedRetention: "Хранить запросы с ошибкой, дней",
    receiptLines: "Строк марок в одном акте списания",
    trueApiTimeout: "Таймаут запроса True API, секунды",
    tokenTimeout: "Таймаут получения токена, секунды"
};

export const gisMtSettingsFormId = "gisMtSettingsForm";

export function createGisMtTab(data) {
    return {
        header: "ГИС МТ",
        body: {
            id: gisMtSettingsFormId,
            view: "form",
            scroll: true,
            elements: [
                Number(labels.interval, "productGroupsIntervalMinutes", data.productGroupsIntervalMinutes ?? 60),
                Number(labels.retention, "gisMtRequestRetentionDays", data.gisMtRequestRetentionDays ?? 1),
                Number(labels.failedRetention, "gisMtFailedRequestRetentionDays", data.gisMtFailedRequestRetentionDays ?? 7),
                Number(labels.receiptLines, "gisMtReceiptLines", data.gisMtReceiptLines ?? 10000),
                Number(labels.trueApiTimeout, "gisMtTrueApiTimeoutSeconds", data.gisMtTrueApiTimeoutSeconds ?? 180),
                Number(labels.tokenTimeout, "gisMtTokenTimeoutSeconds", data.gisMtTokenTimeoutSeconds ?? 30),
                {}
            ]
        }
    };
}
