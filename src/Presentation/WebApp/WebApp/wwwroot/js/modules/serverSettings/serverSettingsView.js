import { loadConfiguration, saveConfigurationSections } from "../../services/ConfigurationService.js";
import { setVetisMenuVisible } from "../../services/VetisMenuService.js";
import { setEtrnMenuVisible } from "../../services/EtrnMenuService.js";
import { createServerTab, serverSettingsFormId } from "./serverTab.js";
import { createGisMtTab, gisMtSettingsFormId } from "./gisMtTab.js";
import { createVetisTab, vetisSettingsFormId } from "./vetisTab.js";
import { createEtrnTab, etrnSettingsFormId } from "./etrnTab.js";
import { createDadataTab, dadataSettingsFormId } from "./dadataTab.js";
import { mapServerSettings } from "./loadedSettings.js";
import { buildConfigurationUpdaters, vetisEndpoint } from "./saveSettings.js";
import { readFieldValues } from "./tabFields.js";

const fieldNames = [
    "apiIpPort",
    "publicAddress",
    "allowDifferentServersAuth",
    "corsOrigins",
    "trustedProxies",
    "allowLegacyAgentApi",
    "isEnabled",
    "logDepth",
    "logLevel",
    "productGroupsIntervalMinutes",
    "gisMtRequestRetentionDays",
    "gisMtFailedRequestRetentionDays",
    "gisMtReceiptLines",
    "gisMtTrueApiTimeoutSeconds",
    "gisMtTokenTimeoutSeconds",
    "vetisEnable",
    "vetisEndpoint",
    "vetisIncomingInterval",
    "vetisIncomingPageSize",
    "vetisAutoQuenchInterval",
    "vetisAutoQuenchBatch",
    "vetisRequireVehicle",
    "vetisApplicationRetention",
    "vetisFailedApplicationRetention",
    "etrnIncomingInterval",
    "etrnEnable",
    "etrnRequestRetention",
    "etrnFailedRequestRetention",
    "dadataEnable",
    "dadataApiKey",
    "dadataSecret",
];

const formIds = [serverSettingsFormId, gisMtSettingsFormId, vetisSettingsFormId, etrnSettingsFormId, dadataSettingsFormId];

export function createServerSettingsRows(serverTab, gisMtTab, vetisTab, etrnTab, dadataTab, onSave) {
    return [
        {
            cols: [
                {
                    view: "button",
                    value: "Сохранить",
                    css: "webix_primary",
                    width: 120,
                    click: () => onSave()
                },
                {}
            ]
        },
        {
            view: "tabview",
            id: "serverSettingsTabView",
            cells: [serverTab, vetisTab, etrnTab, gisMtTab, dadataTab]
        }
    ];
}

export async function persistServerSettings({ endpointField, formsValid, readValues, saveSections, showMenu, showEtrnMenu }) {
    if (endpointField) {
        const endpoint = vetisEndpoint(endpointField.getValue());
        if (endpointField.getValue() !== endpoint)
            endpointField.setValue(endpoint);
    }

    if (!formsValid())
        return { saved: false };

    const values = readValues();
    const saveResult = await saveSections(buildConfigurationUpdaters(values));
    if (!saveResult.result)
        return { saved: false, error: saveResult.error };

    showMenu(!!values.vetisEnable);
    showEtrnMenu?.(!!values.etrnEnable);
    return { saved: true };
}

function formsAreValid() {
    for (const formId of formIds) {
        const form = $$(formId);
        if (form && !form.validate())
            return false;
    }

    return true;
}

class SettingsView {
    constructor(id) {
        this.id = id;
    }

    async loadData() {
        const requestResult = await loadConfiguration();

        if (!requestResult.result) {
            console.error(requestResult);
            webix.message({ type: "error", text: requestResult.error });
            return this;
        }

        const mapped = mapServerSettings(requestResult.value.Content);
        this.server = mapped.server;
        this.gisMt = mapped.server;
        this.vetis = mapped.vetis;
        this.etrn = mapped.etrn;
        this.dadata = mapped.dadata;
        return this;
    }

    renderView() {
        $$("toolbarLabel").setValue("Fmu-Api-Central: Настройки сервера");

        return {
            id: this.id,
            rows: createServerSettingsRows(
                createServerTab(this.server),
                createGisMtTab(this.gisMt),
                createVetisTab(this.vetis),
                createEtrnTab(this.etrn),
                createDadataTab(this.dadata),
                () => this.save()
            )
        };
    }

    async save() {
        const result = await persistServerSettings({
            endpointField: $$("vetisEndpoint"),
            formsValid: formsAreValid,
            readValues: () => readFieldValues(fieldNames),
            saveSections: saveConfigurationSections,
            showMenu: setVetisMenuVisible,
            showEtrnMenu: setEtrnMenuVisible,
        });

        if (!result.saved && result.error) {
            webix.message({ type: "error", text: result.error });
            return;
        }

        if (!result.saved)
            return;

        webix.message({
            type: "success",
            text: "Настройки сохранены. Необходимо перезапустить службу для применения изменений."
        });
    }
}

export default async function createServerSettingsView(id) {
    const view = new SettingsView(id);
    await view.loadData();
    return view.renderView();
}
