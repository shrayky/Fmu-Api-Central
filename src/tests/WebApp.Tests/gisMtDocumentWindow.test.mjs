import test from "node:test";
import assert from "node:assert/strict";
import {
    documentInfoLines,
    documentProducts,
    productsHeader,
    productsHtml,
    sellerLine
} from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/gisMt/gisMtDocumentWindow.js";

globalThis.webix = {
    template: {
        escape: (value) => String(value ?? "")
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
    }
};

const VIEW = { LABELS: { documentProducts: "Товары", documentProductsEmpty: "В документе нет товаров" } };

const PRODUCT = { name: "Сыр", gtin: "04610051410206", quantity: "4", cis: "0104610051410206215Sky" };
const EXPECTED = [{ name: "Сыр", gtin: "04610051410206", quantity: "4", cis: "0104610051410206215Sky" }];

test("товары берутся из body.products ответа doc/info", () => {
    const body = JSON.stringify({ number: "ON_1", body: { products: [PRODUCT] } });

    assert.deepEqual(documentProducts(body), EXPECTED);
});

test("товары находятся и на верхнем уровне, и глубже", () => {
    assert.deepEqual(documentProducts(JSON.stringify({ products: [PRODUCT] })), EXPECTED);
    assert.deepEqual(
        documentProducts(JSON.stringify({ body: { upd: { products: [PRODUCT] } } })),
        EXPECTED
    );
});

test("уже разобранное тело читается как строка", () => {
    assert.deepEqual(documentProducts({ body: { products: [PRODUCT] } }), EXPECTED);
});

test("количество числом и коды списком приводятся к строке", () => {
    const body = JSON.stringify({
        products: [
            { name: "Сыр", gtin: "0461", quantity: 4, cisList: ["0104", "0105"] }
        ]
    });

    assert.deepEqual(documentProducts(body), [
        { name: "Сыр", gtin: "0461", quantity: "4", cis: "0104, 0105" }
    ]);
});

test("без тела и без товаров список пустой", () => {
    assert.deepEqual(documentProducts(""), []);
    assert.deepEqual(documentProducts("not-json"), []);
    assert.deepEqual(documentProducts(JSON.stringify({ body: {} })), []);
});

test("в заголовке вкладки видно число товаров", () => {
    assert.equal(productsHeader(VIEW, 3), "Товары · 3");
    assert.equal(productsHeader(VIEW, 0), "Товары");
});

test("таблица товаров рисуется разметкой с экранированием", () => {
    const html = productsHtml([{ name: "Сыр <50%>", gtin: "0461", quantity: "4", cis: "0104&15" }]);

    assert.match(html, /Сыр &lt;50%&gt;/);
    assert.match(html, /0104&amp;15/);
    assert.match(html, /<th/);
});

test("пустое значение в строке видно прочерком", () => {
    const html = productsHtml([{ name: "Сыр", gtin: "0461", quantity: "", cis: "" }]);

    assert.match(html, /—/);
    assert.match(html, /<tbody><tr>/);
});

const CARD_VIEW = {
    LABELS: {
        documentNumber: "Номер",
        documentDate: "Дата",
        documentKind: "Вид",
        documentStatus: "Статус",
        organization: "Организация",
        seller: "Поставщик",
        deliveryAddress: "Адрес доставки",
        productGroup: "Товарная группа",
        documentMarks: "Кодов"
    },
    _organizations: [{ id: "246109570307", name: "Большаков С.А." }]
};

const CARD = {
    number: "ON_1",
    docDate: "2026-11-25T00:00:00.000Z",
    type: "UNIVERSAL_TRANSFER_DOCUMENT",
    status: "CHECKED_OK",
    organisationInn: "246109570307",
    productGroup: "milk",
    productGroupName: "Молочная продукция",
    marksCount: 0,
    sellerName: 'АО "ИСКРА"',
    sellerInn: "2439001597",
    sellerKpp: "243901001",
    deliveryAddress: "660122, Красноярский край, Красноярск г, д.101, 31 КВ"
};

function cardLine(view, name) {
    return documentInfoLines(view, CARD).find((line) => line[0] === name);
}

test("в шапке название организации, а ИНН справа", () => {
    assert.deepEqual(cardLine(CARD_VIEW, "Организация"), ["Организация", "Большаков С.А.", "ИНН 246109570307"]);
});

test("неизвестная организация остаётся ИНН без повтора справа", () => {
    assert.deepEqual(
        cardLine({ ...CARD_VIEW, _organizations: [] }, "Организация"),
        ["Организация", "246109570307", ""]
    );
});

test("поставщик показывается с ИНН и КПП одной строкой", () => {
    assert.equal(sellerLine(CARD), 'АО "ИСКРА", ИНН 2439001597, КПП 243901001');
    assert.equal(cardLine(CARD_VIEW, "Поставщик")[1], 'АО "ИСКРА", ИНН 2439001597, КПП 243901001');
});

test("в шапке адрес доставки", () => {
    assert.equal(cardLine(CARD_VIEW, "Адрес доставки")[1], "660122, Красноярский край, Красноярск г, д.101, 31 КВ");
});

test("товарная группа показывается по-русски", () => {
    assert.equal(cardLine(CARD_VIEW, "Товарная группа")[1], "Молочная продукция");
});
