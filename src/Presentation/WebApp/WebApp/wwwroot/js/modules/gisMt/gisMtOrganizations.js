import gisMtService from "../../services/gisMtService.js";
import { fillOrganizationSelect, organizationByValue } from "../../utils/organizationFilter.js";

const GROUP_POPUP_WIDTH = 320;

/**
 * Список товарных групп. Выпадающий список не подстраивается под поле отбора:
 * название группы длиннее поля, и при fitMaster список обрезает его справа.
 */
export function groupOptions(options) {
    return {
        fitMaster: false,
        width: GROUP_POPUP_WIDTH,
        body: { data: options }
    };
}

/**
 * Справочник отборов раздела «ГИС МТ»: все доступные учётке фирмы и их товарные группы.
 * Фирма остаётся в списке и после выключения интеграции: загруженные документы и остатки видны,
 * и отбор обязан по ним фильтровать. Вкладки открываются одновременно, поэтому запрос идёт один
 * на всю страницу, а список живёт до её перезагрузки. Ключ отбора — ИНН: в документах и остатках
 * Честного знака другого ключа нет.
 */
export async function loadOrganizations(view) {
    if (view._organizations)
        return view._organizations;

    view._organizationsRequest ??= gisMtService.filters()
        .then((items) => (items || []).map((organization) => ({
            id: organization.inn,
            name: organization.name || organization.inn,
            label: `${organization.name || organization.inn} (${organization.inn})`,
            groups: (organization.productGroups || []).map((group) => ({
                id: group.name,
                value: group.groupName || group.name
            }))
        })));

    try {
        view._organizations = await view._organizationsRequest;
        return view._organizations;
    }
    finally {
        view._organizationsRequest = null;
    }
}

/**
 * Наполняет отбор организаций вместе с пунктом «все» и возвращает выбранный ИНН.
 */
export async function fillOrganizations(view, selectName, allLabel = "Все организации") {
    const organizations = await loadOrganizations(view);

    return fillOrganizationSelect(selectName, organizations, { allLabel })?.id ?? "";
}

/**
 * Название организации по ИНН для подписей карточки и колонок таблиц; неизвестный ИНН даёт пустую строку.
 */
export function organizationName(view, inn) {
    return organizationByValue(view._organizations, inn)?.name ?? "";
}

/**
 * Название организации по ИНН для колонок таблиц; неизвестный ИНН показывается как есть.
 */
export function organizationLabel(view, inn) {
    const name = organizationName(view, inn) || inn || "";

    return `<span title="${webix.template.escape(inn ?? "")}">${webix.template.escape(name)}</span>`;
}
