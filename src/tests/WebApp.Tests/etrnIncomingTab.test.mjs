import { test } from "node:test";
import assert from "node:assert/strict";
import etrnService from "../../Presentation/WebApp/WebApp/wwwroot/js/services/etrnService.js";
import { EtrnIncomingTab } from "../../Presentation/WebApp/WebApp/wwwroot/js/modules/etrn/etrnIncomingTab.js";

const ALL = "__all__";

test("страница входящих наполняет список поставщиков", async () => {
    const rows = [];
    const consignor = fakeSelect(ALL);
    const table = {
        clearAll() {
            rows.length = 0;
        },
        parse(next) {
            rows.push(...next);
        },
        count() {
            return rows.length;
        },
        showProgress() {},
        hideProgress() {},
        showOverlay() {},
        hideOverlay() {},
        getScrollState() {
            return { y: 0 };
        },
        $height: 34,
    };
    globalThis.webix = { extend() {}, message() {}, ProgressBar: {}, OverlayBox: {} };
    globalThis.$$ = (id) => {
        if (id === "etrnIncomingConsignorFilter")
            return consignor;
        if (id === "etrnIncomingTable")
            return table;
        return null;
    };

    const incoming = etrnService.incoming;
    etrnService.incoming = async (filters, skip) => {
        if (filters?.consignor)
            return { rows: [{ consignor: "Чужой" }], hasMore: false };
        if (skip === 0)
            return { rows: Array.from({ length: 20 }, () => ({ consignor: "ООО Бета" })), hasMore: true };

        return { rows: [{ consignor: "ИП Альфа" }], hasMore: false };
    };

    try {
        const tab = new EtrnIncomingTab([]);
        await tab.table.reload({});
        await tab.table._loadNext();
        await tab.table.reload({ consignor: "ООО Бета" });

        const ids = (consignor.options.body?.data ?? consignor.options).map((option) => option.id);
        assert.deepEqual(ids, [ALL, encodeURIComponent("ИП Альфа"), encodeURIComponent("ООО Бета")]);
    }
    finally {
        etrnService.incoming = incoming;
        delete globalThis.$$;
        delete globalThis.webix;
    }
});

function fakeSelect(value = "") {
    return {
        value,
        options: [],
        getValue() {
            return this.value;
        },
        setValue(next) {
            this.value = next;
        },
        define(name, options) {
            this.options = options;
        },
        refresh() {},
        blockEvent() {},
        unblockEvent() {},
        enable() {},
        disable() {},
    };
}
