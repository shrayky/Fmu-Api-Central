const MARGIN = 40;

export function openVetisWindow({ id, title, width, height, body, fill, canClose }) {
    $$(id)?.destructor();

    const close = () => {
        if (canClose && !canClose())
            return;

        $$(id)?.close();
    };

    const dialog = webix.ui({
        view: "window",
        id,
        modal: true,
        move: true,
        resize: true,
        position: fill ? placeOverWorkArea : "center",
        width: fill ? undefined : Math.min(width, window.innerWidth - MARGIN),
        height: fill ? undefined : Math.min(height, window.innerHeight - MARGIN),
        head: {
            view: "toolbar",
            elements: [
                { view: "label", label: title },
                { view: "icon", icon: "wxi-close", click: close },
            ],
        },
        body,
    });

    // Обработчик без view вызывается при любом фокусе. С view — только если фокус на этом элементе, а он остаётся в таблице.
    const closeOnEsc = () => {
        const opened = $$(id);
        if (!opened)
            return false;

        if (canClose && !canClose())
            return false;

        opened.close();
        return false;
    };
    webix.UIManager.addHotKey("esc", closeOnEsc, null);
    dialog.attachEvent("onDestruct", () => webix.UIManager.removeHotKey("esc", closeOnEsc));
    // Вложенное окно снимает Esc карточки, иначе закрываются оба.
    dialog.suspendEsc = () => webix.UIManager.removeHotKey("esc", closeOnEsc);
    dialog.resumeEsc = () => {
        webix.UIManager.removeHotKey("esc", closeOnEsc);
        if ($$(id))
            webix.UIManager.addHotKey("esc", closeOnEsc, null);
    };

    dialog.show();
    return dialog;
}

function placeOverWorkArea(state) {
    const node = $$("body")?.getNode?.();
    const rect = node ? node.getBoundingClientRect() : { left: 0, top: 0, width: window.innerWidth, height: window.innerHeight };
    state.left = rect.left;
    state.top = rect.top;
    state.width = rect.width;
    state.height = rect.height;
}

export function infoTemplate(lines, height) {
    return { view: "template", borderless: true, height, template: infoHtml(lines) };
}

export function infoHtml(lines) {
    return lines
        .filter(([, value]) => value)
        .map(([name, value, right]) => infoRow(name, value, right))
        .join("");
}

/**
 * Заглушка со спиннером поверх окна: подпись и запрос в Честный знак идут секундами,
 * а окно на это время выключается.
 */
export function showStage(dialog, text) {
    const host = dialog.getNode();
    let stage = host.querySelector(".vetis-quench-stage");
    if (!stage) {
        stage = window.document.createElement("div");
        stage.className = "vetis-quench-stage";
        stage.innerHTML = "<div class='vetis-quench-card'><span class='vetis-quench-spin'></span><div class='vetis-quench-text'></div></div>";
        host.appendChild(stage);
    }

    stage.querySelector(".vetis-quench-text").textContent = text;
}

export function hideStage(dialog) {
    dialog?.getNode()?.querySelector(".vetis-quench-stage")?.remove();
}

/**
 * Строка шапки: подпись и значение, а правая часть прижимается к краю шаблона,
 * поэтому ИНН стоит напротив названия организации, а не отдельной строкой.
 */
function infoRow(name, value, right) {
    const label = `<b>${webix.template.escape(name)}:</b> ${webix.template.escape(value)}`;

    if (!right)
        return `<div>${label}</div>`;

    return '<div style="display:flex;justify-content:space-between;gap:12px">'
        + `<span>${label}</span><span>${webix.template.escape(right)}</span></div>`;
}
