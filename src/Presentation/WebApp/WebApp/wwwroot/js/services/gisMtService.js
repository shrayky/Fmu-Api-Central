import { AuthService } from './AuthService.js';

/**
 * Запросы раздела «ГИС МТ»: документы, остатки, каталог, журнал и фоновые задачи.
 */
class GisMtService {
    constructor() {
        this.apiEndpoint = "/api/gis-mt";
        this.authService = AuthService;
    }

    filters() {
        return this._get("filters");
    }

    documents(filters = {}, before = "", beforeNumber = "") {
        return this._get(`documents?${this._query({ ...filters, before, beforeNumber })}`);
    }

    document(number) {
        return this._get(`documents/${encodeURIComponent(number)}`);
    }

    receipt(id) {
        return this._get(`receipts/${encodeURIComponent(id)}`);
    }

    sendReceipt(id) {
        return this._post(`receipts/${encodeURIComponent(id)}/send`);
    }

    returnReceipt(id) {
        return this._post(`receipts/${encodeURIComponent(id)}/return`);
    }

    finishReceipt(id) {
        return this._post(`receipts/${encodeURIComponent(id)}/finish`);
    }

    statusReceipt(id) {
        return this._post(`receipts/${encodeURIComponent(id)}/status`);
    }

    marks(filters = {}, bookmark = "", limit = 50) {
        return this._get(`marks?${this._query({ ...filters, bookmark, limit })}`);
    }

    expiredReport(filters = {}, kind = "totals", signal) {
        return this._get(`reports/expired?${this._query({
            organizationInn: filters.organizationInn,
            productGroup: filters.productGroup,
            kind
        })}`, { signal });
    }

    expiredReportPage(filters = {}, skip = 0, limit = 50, signal) {
        return this._get(`reports/expired?${this._query({
            organizationInn: filters.organizationInn,
            productGroup: filters.productGroup,
            kind: "marks",
            skip,
            limit
        })}`, { signal });
    }

    async expiredReportFile(filters = {}, format, signal) {
        const data = await this.authService.makeAuthenticatedRequest(
            `${this.apiEndpoint}/reports/expired/file?${this._query({
                format,
                organizationInn: filters.organizationInn,
                productGroup: filters.productGroup,
                organizationName: filters.organizationName,
                groupName: filters.groupName,
                formedAt: filters.formedAt
            })}`,
            { signal, responseType: "blob" });

        if (!data.result)
            throw new Error(data.error);

        return { blob: data.value, fileName: data.fileName || "" };
    }

    catalog(filters = {}, skip = 0, limit = 50) {
        return this._get(`catalog?${this._query({ ...filters, skip, limit })}`);
    }

    requests(filters = {}, skip = 0, limit = 50) {
        return this._get(`requests?${this._query({ ...filters, skip, limit })}`);
    }

    request(id) {
        return this._get(`requests/${encodeURIComponent(id)}`);
    }

    jobs() {
        return this._get("jobs");
    }

    _query(values) {
        const query = new URLSearchParams();

        for (const [key, value] of Object.entries(values || {})) {
            if (value === undefined || value === null || value === "") {
                continue;
            }

            query.set(key, String(value));
        }

        return query.toString();
    }

    async _get(path, options) {
        const data = await this.authService.makeAuthenticatedRequest(`${this.apiEndpoint}/${path}`, options);

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }

    async _post(path) {
        const data = await this.authService.makeAuthenticatedRequest(
            `${this.apiEndpoint}/${path}`,
            { method: "POST" });

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }
}

export default new GisMtService();
