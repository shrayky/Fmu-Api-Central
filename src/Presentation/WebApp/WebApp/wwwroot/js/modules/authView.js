import { AuthService } from '../services/AuthService.js';
import {
    bootstrapApiCandidates,
    resolveConfiguredServerUrl,
    sameServerHost,
    trimServerUrl
} from '../utils/net.js';
import createChangePasswordView from './changePasswordView.js';

export default async function createAuthView(onLoginSuccess) {
    let loaded = null;
    try {
        loaded = await AuthService.fetchLoginOptions();
    }
    catch {
        loaded = null;
    }

    const optionsLoaded = loaded != null;
    const options = optionsLoaded ? loaded.options : null;
    const apiBase = optionsLoaded ? loaded.apiBase : "";
    const publicAddress = optionsLoaded ? trimServerUrl(options.publicAddress || "") : "";
    const allowDifferent = optionsLoaded && !!options.allowDifferentServersAuth;
    const publicMatchesPage = !!publicAddress
        && sameServerHost(window.location.origin, publicAddress);

    // Скрывать только на «своём» хосте: publicAddress задан, флаг выключен, хост страницы совпадает.
    // Иначе на localhost с publicAddress=central поле пропадало, логин уходил на прод.
    const showServerField = !optionsLoaded || allowDifferent || !publicMatchesPage;

    const configuredUrl = optionsLoaded
        ? resolveConfiguredServerUrl(
            publicMatchesPage ? publicAddress : "",
            apiBase,
            window.location.origin)
        : (bootstrapApiCandidates()[0] || "");
    const savedUrl = trimServerUrl(localStorage.getItem('serverUrl'));
    const fieldValue = savedUrl
        || (publicMatchesPage ? publicAddress : "")
        || configuredUrl;

    const elements = [];
    if (showServerField) {
        elements.push({
            view: "text",
            label: "Адрес сервера",
            name: "server",
            value: fieldValue,
            required: true,
            labelPosition: "top",
            placeholder: "http://hostname:port",
            clear: true
        });
    }

    elements.push(
        { view: "text", label: "Логин", name: "login", required: true, labelPosition: "top", clear: true },
        { view: "text", type: "password", label: "Пароль", name: "password", required: true, labelPosition: "top" },
        {
            margin: 10,
            cols: [
                {
                    view: "button", value: "Войти", hotkey: "enter", css: "webix_primary", click: async function () {
                        const form = this.getFormView();
                        if (!form.validate()) return;

                        webix.extend(form, webix.ProgressBar);

                        form.showProgress({ type: "icon" });

                        const values = form.getValues();
                        const server = showServerField
                            ? trimServerUrl(values.server)
                            : publicAddress;
                        let result = {};

                        try {
                            result = await AuthService.login(server, values.login, values.password);
                        }
                        catch (error) {
                            const errorMessage = error.message || "Ошибка соединения или авторизации";
                            webix.message({ type: "error", text: errorMessage });

                            form.hideProgress();
                            return;
                        }

                        form.hideProgress();

                        if (result && result.mustChangePassword) {
                            localStorage.setItem('serverUrl', server);
                            $$('authWindow').close();
                            webix.ui(createChangePasswordView({
                                serverUrl: server,
                                login: values.login,
                                currentPassword: values.password,
                                onDone: async () => webix.ui(await createAuthView(onLoginSuccess)).show()
                            })).show();
                            return;
                        }

                        if (result && result.accessToken) {
                            localStorage.setItem('serverUrl', server);
                            webix.message({ type: "success", text: "Успешный вход" });

                            $$('authWindow').close();

                            if (onLoginSuccess) {
                                onLoginSuccess();
                            }
                        } else {
                            webix.message({ type: "error", text: "Неверный формат ответа сервера" });
                        }
                    }
                }
            ]
        }
    );

    const rules = {
        login: webix.rules.isNotEmpty,
        password: webix.rules.isNotEmpty
    };
    if (showServerField)
        rules.server = webix.rules.isNotEmpty;

    return {
        view: "window",
        id: "authWindow",
        width: 550,
        position: "center",
        modal: true,
        css: "webix_dark",
        head: "Авторизация на сервере",
        body: {
            view: "form",
            id: "authForm",
            elements,
            rules
        },
        on: {
            onShow() {
                webix.delay(() => {
                    const form = $$("authForm");
                    if (form)
                        form.focus("login");
                });
            }
        }
    };
}
