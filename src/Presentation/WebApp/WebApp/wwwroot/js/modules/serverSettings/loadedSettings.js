import { vetisEndpoint } from "./saveSettings.js";

export function mapServerSettings(configuration) {
    const server = configuration.serverSettings ?? {};
    const logger = configuration.loggerSettings ?? {};
    const vetis = configuration.vetisSettings ?? {};
    const etrn = configuration.etrnSettings ?? {};
    const dadata = configuration.dadataSettings ?? {};

    return {
        server: {
            apiIpPort: server.apiIpPort,
            productGroupsIntervalMinutes: server.productGroupsIntervalMinutes ?? 60,
            gisMtRequestRetentionDays: server.gisMtRequestRetentionDays ?? 1,
            gisMtFailedRequestRetentionDays: server.gisMtFailedRequestRetentionDays ?? 7,
            gisMtReceiptLines: server.gisMtReceiptLines ?? 10000,
            gisMtTrueApiTimeoutSeconds: server.gisMtTrueApiTimeoutSeconds ?? 180,
            gisMtTokenTimeoutSeconds: server.gisMtTokenTimeoutSeconds ?? 30,
            publicAddress: server.publicAddress || "",
            allowDifferentServersAuth: !!server.allowDifferentServersAuth,
            corsOrigins: (server.corsOrigins || []).join("\n"),
            trustedProxies: (server.trustedProxies || []).join("\n"),
            allowLegacyAgentApi: configuration.security?.allowLegacyAgentApi !== false,
            isEnabled: logger.isEnabled,
            logDepth: logger.logDepth,
            logLevel: logger.logLevel,
        },
        vetis: {
            enable: !!vetis.enable,
            endpoint: vetisEndpoint(vetis.endpoint),
            incomingFetchIntervalMinutes: vetis.incomingFetchIntervalMinutes ?? 5,
            incomingFetchPageSize: vetis.incomingFetchPageSize ?? 100,
            applicationRetentionDays: vetis.applicationRetentionDays ?? 1,
            failedApplicationRetentionDays: vetis.failedApplicationRetentionDays ?? 7,
            autoQuenchIntervalMinutes: vetis.autoQuenchIntervalMinutes ?? 15,
            autoQuenchBatchSize: vetis.autoQuenchBatchSize ?? 20,
            requireVehicleForQuench: !!vetis.requireVehicleForQuench,
        },
        etrn: {
            enable: etrn.enable === true,
            incomingFetchIntervalMinutes: etrn.incomingFetchIntervalMinutes ?? 5,
            requestRetentionDays: etrn.requestRetentionDays ?? 1,
            failedRequestRetentionDays: etrn.failedRequestRetentionDays ?? 7,
        },
        dadata: {
            enable: dadata.enable === true,
            apiKey: dadata.apiKey || "",
            secret: dadata.secret || "",
        }
    };
}
