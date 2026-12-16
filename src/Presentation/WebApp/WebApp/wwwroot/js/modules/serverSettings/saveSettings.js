export const VETIS_DEFAULT_ENDPOINT = "https://api.vetrf.ru";

export function vetisEndpoint(value) {
    const text = String(value || "").trim();
    if (!text)
        return VETIS_DEFAULT_ENDPOINT;

    try {
        const url = new URL(text);
        if (url.protocol !== "http:" && url.protocol !== "https:")
            return text;

        return url.origin;
    }
    catch {
        return text;
    }
}

function lines(value) {
    return String(value || "")
        .split(/\r?\n/)
        .map((item) => item.trim())
        .filter((item) => item.length > 0);
}

export function buildConfigurationUpdaters(values) {
    return {
        serverSettings: _ => ({
            apiIpPort: parseInt(values.apiIpPort),
            productGroupsIntervalMinutes: parseInt(values.productGroupsIntervalMinutes) || 60,
            gisMtRequestRetentionDays: parseInt(values.gisMtRequestRetentionDays) || 1,
            gisMtFailedRequestRetentionDays: parseInt(values.gisMtFailedRequestRetentionDays) || 7,
            gisMtReceiptLines: parseInt(values.gisMtReceiptLines) || 10000,
            gisMtTrueApiTimeoutSeconds: parseInt(values.gisMtTrueApiTimeoutSeconds) || 180,
            gisMtTokenTimeoutSeconds: parseInt(values.gisMtTokenTimeoutSeconds) || 30,
            publicAddress: String(values.publicAddress || "").trim(),
            allowDifferentServersAuth: !!values.allowDifferentServersAuth,
            corsOrigins: lines(values.corsOrigins),
            trustedProxies: lines(values.trustedProxies)
        }),
        loggerSettings: _ => ({
            isEnabled: !!values.isEnabled,
            logDepth: parseInt(values.logDepth),
            logLevel: values.logLevel
        }),
        security: prev => ({
            ...prev,
            allowLegacyAgentApi: !!values.allowLegacyAgentApi
        }),
        // На форме нет таймаута и опроса результата — их нельзя затирать.
        vetisSettings: prev => ({
            ...prev,
            enable: !!values.vetisEnable,
            endpoint: vetisEndpoint(values.vetisEndpoint),
            incomingFetchIntervalMinutes: parseInt(values.vetisIncomingInterval),
            incomingFetchPageSize: parseInt(values.vetisIncomingPageSize),
            autoQuenchIntervalMinutes: parseInt(values.vetisAutoQuenchInterval),
            autoQuenchBatchSize: parseInt(values.vetisAutoQuenchBatch),
            requireVehicleForQuench: !!values.vetisRequireVehicle,
            applicationRetentionDays: parseInt(values.vetisApplicationRetention),
            failedApplicationRetentionDays: parseInt(values.vetisFailedApplicationRetention)
        }),
        etrnSettings: prev => ({
            ...prev,
            enable: !!values.etrnEnable,
            incomingFetchIntervalMinutes: parseInt(values.etrnIncomingInterval),
            requestRetentionDays: parseInt(values.etrnRequestRetention),
            failedRequestRetentionDays: parseInt(values.etrnFailedRequestRetention)
        }),
        // Ключи DaData показываются на вкладке. Не отрисованное поле не должно стирать сохранённый ключ.
        dadataSettings: prev => {
            if (values.dadataEnable === undefined
                && values.dadataApiKey === undefined
                && values.dadataSecret === undefined)
                return prev;

            return {
                ...prev,
                enable: !!values.dadataEnable,
                apiKey: values.dadataApiKey === undefined
                    ? (prev.apiKey ?? "")
                    : String(values.dadataApiKey || "").trim(),
                secret: values.dadataSecret === undefined
                    ? (prev.secret ?? "")
                    : String(values.dadataSecret || "").trim()
            };
        }
    };
}
