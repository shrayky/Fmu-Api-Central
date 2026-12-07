import { filterField } from '../../utils/filterLayout.js';
import { etrnStatusLabel } from '../../utils/etrnFormat.js';
import { salePointFilterOptions } from '../../utils/salePointFormat.js';
import {
    ALL_FILTER_VALUE,
    fillDependentSelect,
    fillOrganizationSelect,
    filterValue,
    organizationOptions
} from '../../utils/organizationFilter.js';

const STATUSES = ["Waiting", "Sending", "Accepted", "Rejected", "Closed", "Foreign"];

/**
 * Отбор журналов ЭТрН: организация, её подключения и торговые точки, статус, номер и поставщик.
 * Шапка одна на входящие документы и журнал запросов, поэтому набор полей задаётся флагами.
 */
export class EtrnFilterBar {
    constructor({ prefix, organizations, withStatus, withJournalSearch, withSalePoint, onChange }) {
        this.organizations = organizations || [];
        this.withStatus = withStatus;
        this.withJournalSearch = withJournalSearch;
        this.withSalePoint = !!withSalePoint;
        this.onChange = onChange;
        this._consignors = [];
        this.ids = {
            organization: `${prefix}OrganizationFilter`,
            connection: `${prefix}ConnectionFilter`,
            salePoint: `${prefix}SalePointFilter`,
            status: `${prefix}StatusFilter`,
            number: `${prefix}NumberFilter`,
            consignor: `${prefix}ConsignorFilter`,
        };
    }

    config() {
        const elements = [
            { view: "button", value: "Обновить", width: 110, click: () => this._refresh() },
            {
                view: "richselect",
                id: this.ids.organization,
                ...filterField(320, 200),
                value: ALL_FILTER_VALUE,
                options: organizationOptions(this.organizations),
                on: { onChange: (organizationId) => this._organizationChanged(organizationId) },
            },
        ];

        if (this.withSalePoint) {
            elements.push({
                view: "richselect",
                id: this.ids.salePoint,
                ...filterField(240, 150),
                value: ALL_FILTER_VALUE,
                disabled: true,
                options: [{ id: ALL_FILTER_VALUE, value: "Все точки" }],
                on: { onChange: () => this.onChange() },
            });
        }

        elements.push({
            view: "richselect",
            id: this.ids.connection,
            ...filterField(320, 200),
            value: ALL_FILTER_VALUE,
            disabled: true,
            options: [{ id: ALL_FILTER_VALUE, value: "Все подключения" }],
            on: { onChange: () => this.onChange() },
        });

        if (this.withStatus) {
            elements.push({
                view: "richselect",
                id: this.ids.status,
                ...filterField(200, 140),
                value: "Waiting",
                options: [{ id: ALL_FILTER_VALUE, value: "Все статусы" }, ...STATUSES.map((status) => ({ id: status, value: etrnStatusLabel({ status }) }))],
                on: { onChange: () => this.onChange() },
            });
        }

        if (this.withJournalSearch) {
            elements.push(
                {
                    view: "text",
                    id: this.ids.number,
                    ...filterField(160, 110),
                    placeholder: "Номер",
                    clear: true,
                    on: {
                        onTimedKeyPress: () => this.onChange(),
                        onChange: () => this.onChange(),
                    },
                },
                {
                    view: "combo",
                    id: this.ids.consignor,
                    ...filterField(220, 140),
                    value: ALL_FILTER_VALUE,
                    newValues: true,
                    placeholder: "Поставщик",
                    clear: true,
                    options: consignorPopup(consignorOptions([])),
                    on: {
                        onTimedKeyPress: () => this.onChange(),
                        onChange: () => this.onChange(),
                    },
                },
            );
        }

        elements.push({});
        return { view: "toolbar", elements };
    }

    values() {
        const values = {
            organizationId: filterValue(this.ids.organization),
            connectionId: filterValue(this.ids.connection),
        };

        if (this.withSalePoint) {
            const salePoint = filterValue(this.ids.salePoint);
            if (salePoint)
                values.salePoint = salePoint;
        }

        if (this.withStatus) {
            values.status = filterValue(this.ids.status);
        }

        if (this.withJournalSearch) {
            const number = ($$(this.ids.number)?.getValue() || "").trim();
            const consignor = consignorQuery($$(this.ids.consignor));
            if (number)
                values.number = number;
            if (consignor)
                values.consignor = consignor;
        }

        return values;
    }

    apply(organizations) {
        this.organizations = organizations || [];
        if (!$$(this.ids.organization)) {
            return;
        }

        const connection = $$(this.ids.connection)?.getValue();
        const salePoint = $$(this.ids.salePoint)?.getValue();
        const selected = fillOrganizationSelect(this.ids.organization, this.organizations);
        this._showConnections(selected?.id ?? ALL_FILTER_VALUE, connection);
        this._showSalePoints(selected?.id ?? ALL_FILTER_VALUE, salePoint);
    }

    /**
     * Первая страница заменяет имена: отбор по поставщику оставляет в ответе одно имя.
     * Прокрутка дополняет список, иначе уже увиденные поставщики пропадали бы.
     */
    fillConsignors(rows, replace) {
        const select = $$(this.ids.consignor);
        if (!select)
            return;

        const names = uniqueConsignors(replace ? [] : this._consignors, rows);
        this._consignors = names;
        fillDependentSelect(this.ids.consignor, consignorOptions(names), {
            keep: select.getValue(),
            wrap: consignorPopup,
        });
    }

    _refresh() {
        this._clearConsignor();
        this.onChange();
    }

    _clearConsignor() {
        if (!this.withJournalSearch)
            return;

        this._consignors = [];
        fillDependentSelect(this.ids.consignor, consignorOptions([]), {
            keep: ALL_FILTER_VALUE,
            wrap: consignorPopup,
        });
    }

    _organizationChanged(organizationId) {
        this._showConnections(organizationId, ALL_FILTER_VALUE);
        this._showSalePoints(organizationId, ALL_FILTER_VALUE);
        this.onChange();
    }

    _showSalePoints(organizationId, keepSalePointId) {
        const organization = this.organizations.find((item) => item.id === organizationId);
        const options = [
            { id: ALL_FILTER_VALUE, value: "Все точки" },
            ...salePointFilterOptions(organization?.salePoints)
                .map((item) => ({ id: item.id || ALL_FILTER_VALUE, value: item.value })),
        ];

        fillDependentSelect(this.ids.salePoint, options, { keep: keepSalePointId, enabled: !!organization });
    }

    _showConnections(organizationId, keepConnectionId) {
        const organization = this.organizations.find((item) => item.id === organizationId);
        const options = [
            { id: ALL_FILTER_VALUE, value: "Все подключения" },
            ...(organization?.connections ?? []).map((item) => ({ id: item.id, value: item.name })),
        ];

        fillDependentSelect(this.ids.connection, options, { keep: keepConnectionId, enabled: !!organization });
    }
}

function consignorOptions(names) {
    return [
        { id: ALL_FILTER_VALUE, value: "Все поставщики" },
        ...names.map((name) => ({ id: consignorId(name), value: optionLabel(name) })),
    ];
}

/**
 * Список шире поля: длинное название иначе обрезается справа.
 * Id кодируется: кавычка в названии рвёт атрибут webix_l_id, и пункт не выбирается.
 */
function consignorPopup(options) {
    const longest = options.reduce((max, option) => Math.max(max, consignorText(option).length), 0);

    return {
        fitMaster: false,
        width: Math.min(640, Math.max(220, longest * 10 + 48)),
        filter: (item, value) => {
            const query = String(value ?? "").trim().toLowerCase();
            if (!query || query === "все поставщики")
                return true;

            return consignorText(item).toLowerCase().includes(query);
        },
        body: { data: options },
    };
}

function consignorQuery(select) {
    if (!select)
        return "";

    const id = String(select.getValue?.() ?? "");
    const selected = !id || id === ALL_FILTER_VALUE ? "" : consignorName(id);
    const typed = consignorInput(select);
    if (typed && typed !== "Все поставщики" && typed !== selected && typed !== optionLabel(selected))
        return typed;

    return selected;
}

function consignorInput(select) {
    if (typeof select.getText === "function")
        return String(select.getText() ?? "").trim();

    const node = select.getInputNode?.();
    if (node && node.value != null)
        return String(node.value).trim();

    return "";
}

function consignorText(option) {
    return option.id === ALL_FILTER_VALUE ? option.value : consignorName(option.id);
}

function consignorId(name) {
    return encodeURIComponent(name);
}

function consignorName(id) {
    if (!id)
        return "";

    try {
        return decodeURIComponent(id);
    } catch {
        return id;
    }
}

function uniqueConsignors(previous, rows) {
    const names = new Set(previous);
    for (const row of rows || []) {
        const name = String(row?.consignor ?? "").trim();
        if (name)
            names.add(name);
    }

    return [...names].sort((left, right) => left.localeCompare(right, "ru"));
}

/** Webix рисует value пункта как разметку. */
function optionLabel(text) {
    return text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
}
