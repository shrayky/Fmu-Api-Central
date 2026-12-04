import { filterField } from '../../utils/filterLayout.js';
import { incomingStatusLabel, vetisCountLabel } from '../../utils/vetisFormat.js';
import { salePointFilterOptions } from '../../utils/salePointFormat.js';
import {
    ALL_FILTER_VALUE,
    fillDependentSelect,
    fillOrganizationSelect,
    filterValue,
    organizationOptions
} from '../../utils/organizationFilter.js';

const STATUSES = ["accepted", "partial", "notAccepted", "rejected"];

/** Число непринятых пишется в подписи пункта: по нему видно, где ждут документы. */
function organizationLabel(organization) {
    return vetisCountLabel(organization.name, organization.notAcceptedCount);
}

/**
 * Отбор журналов «Ветис»: организация с числом непринятых, её предприятия и торговые точки,
 * статус и GUID ВСД. Числа у фирм и предприятий дописываются вторым запросом счётчиков.
 */
export class VetisFilterBar {
    constructor({ prefix, organizations, withStatus, withVsd, withSalePoint, onChange }) {
        this.organizations = organizations || [];
        this.withStatus = withStatus;
        this.withVsd = withVsd;
        this.withSalePoint = !!withSalePoint;
        this.onChange = onChange;
        this.ids = {
            organization: `${prefix}OrganizationFilter`,
            enterprise: `${prefix}EnterpriseFilter`,
            salePoint: `${prefix}SalePointFilter`,
            status: `${prefix}StatusFilter`,
            vsd: `${prefix}VsdFilter`,
        };
    }

    config() {
        const elements = [
            { view: "button", value: "Обновить", width: 110, click: () => this.onChange() },
            {
                view: "richselect",
                id: this.ids.organization,
                ...filterField(320, 200),
                value: ALL_FILTER_VALUE,
                options: this._organizationOptions(),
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

        elements.push(
            {
                view: "richselect",
                id: this.ids.enterprise,
                ...filterField(320, 200),
                value: ALL_FILTER_VALUE,
                disabled: true,
                options: [{ id: ALL_FILTER_VALUE, value: "Все предприятия" }],
                on: { onChange: () => this.onChange() },
            }
        );

        if (this.withStatus) {
            elements.push({
                view: "richselect",
                id: this.ids.status,
                ...filterField(200, 140),
                value: "notAccepted",
                options: [{ id: ALL_FILTER_VALUE, value: "Все статусы" }, ...STATUSES.map((status) => ({ id: status, value: incomingStatusLabel(status) }))],
                on: { onChange: () => this.onChange() },
            });
        }

        if (this.withVsd) {
            elements.push({
                view: "text",
                id: this.ids.vsd,
                ...filterField(320, 200),
                placeholder: "GUID ВСД",
                clear: true,
                on: {
                    onTimedKeyPress: () => this.onChange(),
                    onChange: () => this.onChange(),
                },
            });
        }

        elements.push({});

        return { view: "toolbar", elements };
    }

    values() {
        const values = {
            organizationId: filterValue(this.ids.organization),
            enterpriseGuid: filterValue(this.ids.enterprise),
        };

        if (this.withSalePoint) {
            const salePoint = filterValue(this.ids.salePoint);
            if (salePoint)
                values.salePoint = salePoint;
        }

        if (this.withStatus) {
            values.status = filterValue(this.ids.status);
        }

        const vsdUuid = this._vsdUuid();
        if (vsdUuid)
            values.vsdUuid = vsdUuid;

        return values;
    }

    _vsdUuid() {
        if (!this.withVsd)
            return "";

        const value = ($$(this.ids.vsd)?.getValue() || "").trim();
        if (/^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/.test(value))
            return value;
        if (/^[0-9a-fA-F]{32}$/.test(value))
            return value;

        return "";
    }

    _organizationChanged(organizationId) {
        this._showEnterprises(organizationId, ALL_FILTER_VALUE);
        this._showSalePoints(organizationId, ALL_FILTER_VALUE);
        this.onChange();
    }

    apply(organizations) {
        this.organizations = organizations || [];
        if (!$$(this.ids.organization))
            return;

        const enterpriseId = $$(this.ids.enterprise)?.getValue();
        const salePointId = $$(this.ids.salePoint)?.getValue();
        const selected = fillOrganizationSelect(this.ids.organization, this.organizations, { label: organizationLabel });
        const organizationId = selected?.id ?? ALL_FILTER_VALUE;
        this._showEnterprises(organizationId, enterpriseId);
        this._showSalePoints(organizationId, salePointId);
    }

    _organizationOptions() {
        return organizationOptions(this.organizations, { label: organizationLabel });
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

    _showEnterprises(organizationId, keepEnterpriseId) {
        const organization = this.organizations.find((item) => item.id === organizationId);
        const enterprises = organization?.enterprises ?? [];
        const options = [
            { id: ALL_FILTER_VALUE, value: "Все предприятия" },
            ...enterprises.map((item) => ({
                id: item.guid,
                value: vetisCountLabel(item.name, item.notAcceptedCount),
            })),
        ];

        fillDependentSelect(this.ids.enterprise, options, { keep: keepEnterpriseId, enabled: !!organization });
    }
}
