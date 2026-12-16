export function ApiServerAddress(controllerName = "") {
    let address = localStorage.getItem('serverUrl');
    return `${address}/api${controllerName}`;
}

export function ServerAddress() {
    return localStorage.getItem('serverUrl');
}

/** Порт API по умолчанию — как ServerSettings.ApiIpPort; WebApp слушает 2580 отдельно. */
export const DEFAULT_API_PORT = 2579;

export function trimServerUrl(value) {
    return String(value || "").trim().replace(/\/+$/, "");
}

/** Кандидаты API до логина: сохранённый URL, origin страницы, hostname:2579. */
export function bootstrapApiCandidates(pageOrigin = window.location.origin, hostname = window.location.hostname) {
    const saved = trimServerUrl(localStorage.getItem("serverUrl"));
    const origin = trimServerUrl(pageOrigin);
    const byPort = trimServerUrl(`${window.location.protocol}//${hostname}:${DEFAULT_API_PORT}`);
    // На :2580 origin — WebApp без /api; сначала пробуем порт API, иначе в консоли 404.
    const order = String(window.location.port) === "2580"
        ? [saved, byPort, origin]
        : [saved, origin, byPort];
    const list = [];
    for (const item of order) {
        if (item && !list.includes(item))
            list.push(item);
    }
    return list;
}

/**
 * Куда слать логин при скрытом поле: publicAddress, иначе base API
 * (тот, что ответил на login-options), иначе origin страницы.
 */
export function resolveConfiguredServerUrl(publicAddress, apiBase, pageOrigin) {
    return trimServerUrl(publicAddress)
        || trimServerUrl(apiBase)
        || trimServerUrl(pageOrigin);
}

/** Совпадает ли хост страницы с publicAddress (localhost ≠ central.fmuapi.ru). */
export function sameServerHost(pageOrigin, serverUrl) {
    try {
        return new URL(pageOrigin).hostname === new URL(serverUrl).hostname;
    }
    catch {
        return false;
    }
}

export function SaveFormData(id, args) {
    let button = $$(id);

    let form = button.getFormView();

    if (form == undefined)
        return;

    if (!form.validate())
        return;

    form.disable();

    let updateDateTableId = form.config.dataTableId;
    let closeWindowAfterSave = form.config.closeWindowAfterSave;

    let controllerName = form.config.save.url;

    if (controllerName == undefined)
        controllerName = form.config.url.source;

    if (controllerName.indexOf("->") > 0)
    {
        let controllerNameSplited = controllerName.split("->");
        controllerName = controllerNameSplited[1];
    }

    let apiServerAddress = ApiServerAddress(controllerName);

    let fd = form.getValues();
    let data = JSON.stringify(form.getValues());

    webix.ajax()
        .post(apiServerAddress, data)
        .then(answer =>
        {
            let packet = answer.json();

            if (!packet.isSuccess) {
                webix.message(packet.message);
                return;
            }

            if (updateDateTableId != undefined) {
                let updateTable = $$(updateDateTableId);

                let element = updateTable.getItem(packet.content.id);

                if (element == undefined)
                    updateTable.add(packet.content);
                else
                    updateTable.updateItem(packet.content.id, packet.content);

                if (closeWindowAfterSave != undefined) {
                    if (closeWindowAfterSave) {
                        let window = form.getTopParentView();

                        if (window.config.view == "window")
                            $$(window.config.id).close()
                    }
                }
            }


        })
        .finally( _ =>
        { 
            form.enable();
        });
}