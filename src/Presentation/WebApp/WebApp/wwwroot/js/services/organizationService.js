import { AuthService } from './AuthService.js';

class OrganizationService {
    constructor() {
        this.apiEndpoint = "/api/organization";
        this.authService = AuthService;
    }

    async list(pageNumber = 1, pageSize = 50) {
        const endpoint = `${this.apiEndpoint}?page=${pageNumber}&pageSize=${pageSize}`;
        const data = await this.authService.makeAuthenticatedRequest(endpoint);

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }

    async create(payload) {
        const data = await this.authService.makeAuthenticatedRequest(this.apiEndpoint, {
            method: "POST",
            headers: {
                "Content-Type": "application/json"
            },
            body: JSON.stringify(payload)
        });

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }

    async delete(id) {
        const data = await this.authService.makeAuthenticatedRequest(`${this.apiEndpoint}/${id}`, {
            method: "DELETE"
        });

        if (!data.result) {
            throw new Error(data.error);
        }

        return true;
    }

    async certificates() {
        const data = await this.authService.makeAuthenticatedRequest("/api/digitalSignature");

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value || [];
    }

    async uploadCertificate(file) {
        const formData = new FormData();
        formData.append("file", file);

        const data = await this.authService.makeAuthenticatedRequest("/api/digitalSignature", {
            method: "POST",
            body: formData
        });

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value || [];
    }

    async getToken(inn) {
        const endpoint = `/api/ts/token/inn?inn=${encodeURIComponent(inn)}`;
        const data = await this.authService.makeAuthenticatedRequest(endpoint);

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }

    /** Добавляет недостающие МОД по сохранённым точкам и товарным группам. */
    async syncMods(organizationId) {
        const data = await this.authService.makeAuthenticatedRequest(
            `${this.apiEndpoint}/${encodeURIComponent(organizationId)}/gismt/mods`,
            { method: "POST" }
        );

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }

    /** Ставит в очередь операцию ГИС МТ для организации. */
    async enqueueGisMt(organizationId, operation) {
        const data = await this.authService.makeAuthenticatedRequest(
            `${this.apiEndpoint}/${encodeURIComponent(organizationId)}/gismt/${operation}`,
            { method: "POST" }
        );

        if (!data.result) {
            throw new Error(data.error);
        }

        return true;
    }

    async checkEtrn(id, payload) {
        const data = await this.authService.makeAuthenticatedRequest(
            `${this.apiEndpoint}/${encodeURIComponent(id)}/etrn/check`,
            {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify(payload)
            }
        );

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }

    async checkVetis(id, payload) {
        return this._vetis(id, "check", payload);
    }

    async listVetisEnterprises(id, payload) {
        return this._vetis(id, "enterprises", payload);
    }

    async salePointUsage(id, uid) {
        const data = await this.authService.makeAuthenticatedRequest(
            `${this.apiEndpoint}/${encodeURIComponent(id)}/sale-points/${encodeURIComponent(uid)}/usage`
        );

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }

    /** Дома DaData по адресу из окна торговой точки. */
    async dadataAddress(address) {
        const data = await this.authService.makeAuthenticatedRequest(`${this.apiEndpoint}/dadata-address`, {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ address })
        });

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value || [];
    }

    async parseVetisLetter(text) {
        const data = await this.authService.makeAuthenticatedRequest(`${this.apiEndpoint}/vetis/letter`, {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ text })
        });

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }

    async _vetis(id, action, payload) {
        const data = await this.authService.makeAuthenticatedRequest(
            `${this.apiEndpoint}/${encodeURIComponent(id)}/vetis/${action}`,
            {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify(payload)
            }
        );

        if (!data.result) {
            throw new Error(data.error);
        }

        return data.value;
    }
}

export default new OrganizationService();
