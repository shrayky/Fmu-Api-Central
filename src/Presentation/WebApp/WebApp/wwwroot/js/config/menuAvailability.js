import { canSeeMenu } from "./roleAccess.js";

export function visibleMenuItems(menuItems, vetisEnabled, etrnEnabled = false, gisMtEnabled = false, role = "Administrator") {
    return Object.values(menuItems).filter((item) => {
        if (!canSeeMenu(role, item.id))
            return false;

        if (item.requiresVetis && !vetisEnabled)
            return false;

        if (item.requiresEtrn && !etrnEnabled)
            return false;

        if (item.requiresGisMt && !gisMtEnabled)
            return false;

        return true;
    });
}

/** Позиция среди уже показанных пунктов: считаем показанные пункты, стоящие в полном меню раньше нужного. */
export function menuInsertIndex(menuItems, shownIds, id) {
    const order = Object.values(menuItems).map((item) => item.id);
    return order
        .slice(0, order.indexOf(id))
        .filter((itemId) => shownIds.includes(itemId))
        .length;
}
