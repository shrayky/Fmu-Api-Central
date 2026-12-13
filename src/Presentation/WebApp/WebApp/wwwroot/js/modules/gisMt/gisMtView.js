import { catalogBody, loadCatalog } from "./gisMtCatalogTab.js";
import { documentsBody, loadDocuments } from "./gisMtDocumentsTab.js";
import { jobsBody, startJobsWatch, stopJobsWatch } from "./gisMtJobsTab.js";
import { loadMarks, marksBody } from "./gisMtMarksTab.js";
import { loadRequests, requestsBody } from "./gisMtRequestsTab.js";

/**
 * Раздел «ГИС МТ»: документы, остатки, каталог GTIN, журнал запросов и фоновые задачи.
 * Данные вкладки запрашиваются при первом показе и при смене отбора; журналы документов
 * и запросов обновляются кнопкой «Обновить».
 */
class GisMtView {
    constructor(id) {
        this.id = id;
        this.tabsId = "gisMtTabs";

        this.LABELS = {
            title: "Fmu-Api-Central: ГИС МТ",
            documentsTab: "Документы",
            marksTab: "Остатки",
            reports: "Отчеты",
            reportShort: "Марки с истекшим сроком годности (кратко)",
            reportFull: "Марки с истекшим сроком годности (полный)",
            reportForming: "Отчет формируется",
            reportCancel: "Отмена",
            reportPdf: "PDF",
            reportCsv: "CSV",
            reportOrganization: "Организация",
            reportCount: "Количество",
            reportName: "Название",
            reportCode: "Код",
            catalogTab: "Каталог",
            requestsTab: "Запросы",
            jobsTab: "Фоновые задачи",
            organization: "Организация",
            organizationInn: "ИНН организации",
            seller: "Поставщик",
            deliveryAddress: "Адрес доставки",
            productGroup: "Товарная группа",
            expired: "Просрочен",
            introduced: "В обороте",
            documentKind: "Вид",
            documentNumber: "Номер",
            documentDate: "Дата",
            documentStatus: "Статус",
            gisMtStatus: "Статус ГИС МТ",
            awaitingGisStatus: "Ожидают статус ГИС МТ",
            gisMtStatusText: "Ошибки ГИС МТ",
            documentMarks: "Кодов",
            documentBody: "Ответ doc/info",
            documentProducts: "Товары",
            documentProductsEmpty: "В ответе Честного знака нет состава документа",
            productQuantity: "Количество",
            documentBodyEmpty: "Тело документа не сохранено: загрузите документ заново",
            receiptTitle: "Акт списания",
            receiptDocument: "Документ ГИС МТ",
            receiptSend: "Отправить в ГИС МТ",
            receiptSending: "Отправка в ГИС МТ",
            receiptSent: "Акт отправлен",
            receiptNotSent: "Акт не отправлен",
            receiptReturn: "Вернуть в черновик",
            receiptReturnTitle: "Возврат в черновик",
            receiptReturnQuestion: "Акт снова станет черновиком, отправку можно повторить. "
                + "Если Честный знак уже принял документ, повтор создаст второй.",
            receiptReturned: "Акт возвращён в черновик",
            receiptFinish: "Дописать отправку",
            receiptFinishing: "Пометка «списана»",
            receiptFinished: "Акт дописан: отправлен",
            receiptStatusCheck: "Проверить статус",
            receiptStatusChecking: "Проверка статуса ГИС МТ",
            receiptStatusChecked: "Статус ГИС МТ обновлён",
            cis: "КИ",
            markName: "Название",
            markStatus: "Статус",
            gtin: "GTIN",
            sgtin: "sGTIN",
            km: "КМ",
            loadedAt: "Загружено",
            expireDate: "Срок годности",
            requestMethod: "Метод",
            requestParameters: "Параметры",
            requestState: "Ответ",
            requestOk: "Успешно",
            requestFailed: "Ошибка",
            requestWhen: "Время",
            requestError: "Ошибка",
            requestBody: "Тело запроса",
            responseBody: "Тело ответа",
            refresh: "Обновить",
            allOrganizations: "Все организации",
            allStatuses: "Все статусы",
            allGroups: "Все группы",
            catalogSearchHint: "Поиск по GTIN",
            markSearchHint: "Поиск по sGTIN / КИ",
            jobKind: "Вид работы",
            jobState: "Состояние",
            jobAt: "Обновлено",
            jobNext: "Следующий запуск"
        };

        this.NAMES = {
            tabs: this.tabsId,
            documentsInn: "gisMtDocumentsInn",
            documentsStatus: "gisMtDocumentsStatus",
            marksInn: "gisMtMarksInn",
            marksGroup: "gisMtMarksGroup",
            marksExpired: "gisMtMarksExpired",
            marksIntroduced: "gisMtMarksIntroduced",
            marksSearch: "gisMtMarksSearch",
            requestsInn: "gisMtRequestsInn",
            catalogGtin: "gisMtCatalogGtin",
            catalogGroup: "gisMtCatalogGroup"
        };
    }

    renderView() {
        if ($$("toolbarLabel")) {
            $$("toolbarLabel").setValue(this.LABELS.title);
        }

        return {
            id: this.id,
            rows: [
                {
                    view: "tabview",
                    id: this.tabsId,
                    cells: [
                        { header: this.LABELS.documentsTab, body: documentsBody(this) },
                        { header: this.LABELS.marksTab, body: marksBody(this) },
                        { header: this.LABELS.catalogTab, body: catalogBody(this) },
                        { header: this.LABELS.requestsTab, body: requestsBody(this) },
                        { header: this.LABELS.jobsTab, body: jobsBody(this) }
                    ]
                }
            ],
            onDestruct: () => stopJobsWatch()
        };
    }
}

export default async function createGisMtView(id) {
    const view = new GisMtView(id);
    const config = view.renderView();

    // Таблицы появляются после монтирования конфигурации, поэтому первый запрос идёт следующим шагом.
    setTimeout(() => {
        loadDocuments(view);
        loadMarks(view);
        loadCatalog(view);
        loadRequests(view);
        startJobsWatch(view);
    }, 0);

    return config;
}
