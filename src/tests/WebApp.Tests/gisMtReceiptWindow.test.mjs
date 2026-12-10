import test from "node:test";
import assert from "node:assert/strict";
import { receiptColumns, receiptInfoLines, receiptRows } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtReceiptWindow.js";

globalThis.webix = {
    template: {
        escape: (value) => String(value ?? "")
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
    }
};

const VIEW = {
    LABELS: {
        documentStatus: "Статус",
        gisMtStatus: "Статус ГИС МТ",
        gisMtStatusText: "Ошибки ГИС МТ",
        organization: "Организация",
        productGroup: "Товарная группа",
        receiptDocument: "Документ ГИС МТ",
        documentMarks: "Кодов",
        requestError: "Ошибка",
        markName: "Название",
        expireDate: "Срок годности",
        cis: "КИ",
        receiptSend: "Отправить в ГИС МТ",
        receiptReturn: "Вернуть в черновик",
        receiptFinish: "Дописать отправку",
        receiptStatusCheck: "Проверить статус"
    }
};

const RECEIPT = {
    id: "r1",
    status: "draft",
    statusLabel: "Черновик",
    organisationInn: "246109570307",
    productGroup: "milk",
    productGroupName: "Молочная продукция",
    gisMtDocumentId: "",
    gisMtStatus: "",
    gisMtStatusLabel: "",
    gisMtStatusText: "",
    error: "",
    createdAt: "2026-11-25T09:55:00.000Z",
    lines: [{ name: "Молоко 3,2%", cis: "0104607031100929215lwbZOF=LGr" }]
};

test("в акте три колонки: название, срок годности и КИ, без sGTIN и GTIN", () => {
    const columns = receiptColumns(VIEW);

    assert.deepEqual(columns.map((column) => column.id), ["name", "expireDate", "cis"]);
    assert.deepEqual(columns.map((column) => column.header), ["Название", "Срок годности", "КИ"]);
});

test("срок годности показывается датой, без срока — пусто", () => {
    const expiry = receiptColumns(VIEW).find((column) => column.id === "expireDate");

    assert.equal(expiry.template({ expireDate: "2026-11-20T10:00:00" }), "20.11.2026");
    assert.equal(expiry.template({ expireDate: null }), "");
});

test("КИ выводится экранированным, иначе разметка таблицы ломается", () => {
    const cis = receiptColumns(VIEW).find((column) => column.id === "cis");

    assert.equal(cis.template({ cis: "0104&15<21>x" }), "0104&amp;15&lt;21&gt;x");
    assert.equal(cis.template({ cis: "" }), "");
});

test("название строки тоже экранируется", () => {
    const name = receiptColumns(VIEW).find((column) => column.id === "name");

    assert.equal(name.template({ name: "Сыр <50%>" }), "Сыр &lt;50%&gt;");
});

test("в шапке акта статус, статус и ошибки ГИС МТ, организация, группа, документ, число кодов и ошибка", () => {
    assert.deepEqual(receiptInfoLines(VIEW, RECEIPT), [
        ["Статус", "Черновик"],
        ["Статус ГИС МТ", ""],
        ["Ошибки ГИС МТ", ""],
        ["Организация", "246109570307"],
        ["Товарная группа", "Молочная продукция"],
        ["Документ ГИС МТ", ""],
        ["Кодов", "1"],
        ["Ошибка", ""]
    ]);
});

test("организация показывается названием и ИНН в скобках", () => {
    const view = {
        ...VIEW,
        _organizations: [{ id: "246109570307", name: "Большаков С.А." }]
    };

    const organization = receiptInfoLines(view, RECEIPT).find((line) => line[0] === "Организация");

    assert.deepEqual(organization, ["Организация", "Большаков С.А. (246109570307)"]);
});

test("название, совпадающее с ИНН, в шапке не повторяется", () => {
    const view = {
        ...VIEW,
        _organizations: [{ id: "246109570307", name: "246109570307" }]
    };

    const organization = receiptInfoLines(view, RECEIPT).find((line) => line[0] === "Организация");

    assert.deepEqual(organization, ["Организация", "246109570307"]);
});

test("панель действий: у черновика отправка, у ошибки возврат, у отправляемого — дописывание, у отправленного — проверка статуса", () => {
    const actions = { onSend: () => {}, onReturn: () => {}, onFinish: () => {}, onCheck: () => {} };
    const buttons = (receipt) => receiptRows(VIEW, receipt, actions)
        .filter((row) => row.view === "toolbar")
        .flatMap((row) => row.elements.map((element) => element.id).filter(Boolean));

    assert.deepEqual(buttons(RECEIPT), ["gisMtReceiptSend"]);
    assert.deepEqual(buttons({ ...RECEIPT, status: "error" }), ["gisMtReceiptReturn"]);
    assert.deepEqual(
        buttons({ ...RECEIPT, status: "sending", gisMtDocumentId: "doc-1" }),
        ["gisMtReceiptFinish"]);
    assert.deepEqual(
        buttons({ ...RECEIPT, status: "sent", gisMtDocumentId: "doc-1" }),
        ["gisMtReceiptCheckStatus"]);
    assert.deepEqual(buttons({ ...RECEIPT, status: "sending" }), []);
});

test("таблица забирает оставшуюся высоту, иначе панель растягивается на пол-окна", () => {
    const rows = receiptRows(VIEW, RECEIPT, { onSend: () => {}, onReturn: () => {} });
    const table = rows.find((row) => row.view === "datatable");
    const info = rows.find((row) => row.view === "template");

    assert.equal(table.gravity, 1);
    assert.equal(info.height, 220);
    assert.equal(rows[rows.length - 1].view, "datatable");
});
