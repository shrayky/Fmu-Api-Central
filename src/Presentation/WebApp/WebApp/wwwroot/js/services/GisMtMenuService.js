import { MENU_ITEMS } from '../config/menu.js';
import { menuInsertIndex } from '../config/menuAvailability.js';
import { canSeeMenu, roleFromAccessToken } from '../config/roleAccess.js';
import { AuthService } from './AuthService.js';
import { loadConfiguration } from './ConfigurationService.js';

const SIDEBAR_ID = "mainSidebar";
const GIS_MT_ID = "gisMtSettings";

export function setGisMtMenuVisible(enabled) {
    const sidebar = $$(SIDEBAR_ID);
    if (!sidebar) {
        return;
    }

    const shown = sidebar.exists(GIS_MT_ID);
    const visible = enabled && canSeeMenu(roleFromAccessToken(AuthService.getToken()), GIS_MT_ID);
    if (visible && !shown) {
        const shownIds = Object.values(MENU_ITEMS).map((item) => item.id).filter((id) => sidebar.exists(id));
        const item = Object.values(MENU_ITEMS).find((entry) => entry.id === GIS_MT_ID);
        sidebar.add(item, menuInsertIndex(MENU_ITEMS, shownIds, GIS_MT_ID));
    }

    if (!visible && shown) {
        sidebar.remove(GIS_MT_ID);
    }
}

export function gisMtWorkspaceEnabled(configuration) {
    const value = configuration?.value ?? {};

    return value.gisMtWorkspace?.enable === true
        || value.GisMtWorkspace?.enable === true
        || value.Content?.gisMtWorkspace?.enable === true;
}

export async function syncGisMtMenu() {
    const configuration = await loadConfiguration();
    setGisMtMenuVisible(gisMtWorkspaceEnabled(configuration));
}
