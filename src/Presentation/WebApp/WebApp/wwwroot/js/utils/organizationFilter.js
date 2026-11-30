/**
 * Отбор по организации для журналов разделов «ГИС МТ», «ЭТрН» и «Ветис»: пункт «все»,
 * список фирм и зависимый список (товарные группы, предприятия, подключения, торговые точки).
 * Правила одни на все журналы: маркер «все», сохранение выбора только для существующей фирмы
 * и выключение зависимого поля, пока фирма не выбрана.
 */

/**
 * Значение «без отбора»: Webix не умеет очищать richselect, поэтому «все» — отдельный пункт списка.
 * Тот же маркер служит значением зависимых списков: «все предприятия», «все группы».
 */
export const ALL_FILTER_VALUE = "__all__";

/**
 * Пункты списка организаций. Организация — запись с id (ключ отбора), name и необязательной
 * подписью label: в ГИС МТ ключ — ИНН, и подпись показывает его рядом с названием.
 */
export function organizationOptions(organizations, { allLabel = "Все организации", label } = {}) {
    const text = label ?? ((organization) => organization.label || organization.name || organization.id);

    return [
        { id: ALL_FILTER_VALUE, value: allLabel },
        ...(organizations || []).map((organization) => ({ id: organization.id, value: text(organization) }))
    ];
}

/**
 * Значение отбора из выпадающего списка: пункт «все» и пустое поле дают пустую строку.
 */
export function filterValue(selectName) {
    const value = String($$(selectName)?.getValue() ?? "");

    return value === ALL_FILTER_VALUE ? "" : value;
}

/**
 * Организация по значению отбора; null — выбрано «все» или такой фирмы в списке нет.
 */
export function organizationByValue(organizations, value) {
    if (!value)
        return null;

    return (organizations || []).find((organization) => String(organization.id) === String(value)) ?? null;
}

/**
 * Наполняет отбор организаций и возвращает выбранную фирму. Прежний выбор остаётся, только если
 * организация ещё в списке: иначе отбор молча фильтровал бы по фирме, которой в справочнике нет.
 */
export function fillOrganizationSelect(selectName, organizations, { allLabel = "Все организации", label } = {}) {
    const select = $$(selectName);
    if (!select)
        return null;

    const options = organizationOptions(organizations, { allLabel, label });
    const keep = String(select.getValue() ?? "");
    const next = options.some((option) => String(option.id) === keep) ? keep : ALL_FILTER_VALUE;

    select.blockEvent();
    select.define("options", options);
    select.refresh();
    select.setValue(next);
    select.unblockEvent();

    return organizationByValue(organizations, next === ALL_FILTER_VALUE ? "" : next);
}

/**
 * Пересобирает зависимый список после смены организации: прежний выбор сохраняется, если пункт
 * ещё есть, а без выбранной фирмы поле выключается. wrap — обёртка пунктов для списка,
 * которому нужна своя ширина (товарные группы ГИС МТ).
 */
export function fillDependentSelect(selectName, options, { keep = "", enabled = true, wrap = null } = {}) {
    const select = $$(selectName);
    if (!select)
        return "";

    const next = keep && options.some((option) => option.id === keep) ? keep : ALL_FILTER_VALUE;

    select.blockEvent();
    select.define("options", wrap ? wrap(options) : options);
    select.refresh();
    select.setValue(next);
    select.unblockEvent();

    if (enabled)
        select.enable();
    else
        select.disable();

    return next === ALL_FILTER_VALUE ? "" : next;
}
