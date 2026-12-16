import "../utils/customComponents.js";
import { InitProxy } from '../utils/proxy.js';
import { AuthService } from '../services/AuthService.js';
import { RouterService } from '../services/RouterService.js';
import { createLayout, createTopToolbarWithLogout } from '../components/Layout.js';
import { Sidebar } from '../components/Sidebar.js';
import { MENU_ITEMS } from '../config/menu.js';
import { visibleMenuItems } from '../config/menuAvailability.js';
import { canSeeMenu, homeMenu } from '../config/roleAccess.js';
import { syncVetisMenu } from '../services/VetisMenuService.js';
import { syncEtrnMenu } from '../services/EtrnMenuService.js';
import { syncGisMtMenu } from '../services/GisMtMenuService.js';
import { registerWebixEditors } from "../utils/webixEditors.js";

import informationView from '../modules/informationView.js';
import createAuthView from '../modules/authView.js';
import createCouchDbSettingsView from '../modules/couchDbSettingsView.js';
import createGisMtView from '../modules/gisMt/gisMtView.js';
import createServerSettingsView from '../modules/serverSettings/serverSettingsView.js';
import createLogsView from '../modules/logsView.js';
import createSoftwareUpdatesListView from '../modules/softwareUpdates/softwareUpdatesListView.js';
import createInstanceListView from '../modules/instanceMonitoring/instanceListView.js';
import createInstanceGroupListView from '../modules/instanceGroup/instanceGroupListView.js';
import createSettingsSchemaListView from '../modules/settingsSchema/settingsSchemaListView.js';
import createOrganizationListView from '../modules/organization/organizationListView.js';
import createMarkCheckStatisticsListView from '../modules/markCheckStatistics/markCheckStatisticsListView.js';
import createCrptViolationsListView from '../modules/crptViolations/crptViolationsListView.js';
import createAlertSettingsView from '../modules/alertSettingsView.js';
import createServiceView from '../modules/serviceView.js';
import createUsersListView from '../modules/users/usersListView.js';
import createVetisView from '../modules/vetis/vetisView.js';
import createEtrnView from '../modules/etrn/etrnView.js';

registerWebixEditors();

class App {
    constructor() {
        this.router = new RouterService();
        this.bodyId = "body";
        this.initRoutes();
    }

    initRoutes() {
        this.router.register("information", () => informationView);
        this.router.register("couchDbSettings", async (id) => await createCouchDbSettingsView(id));
        this.router.register("gisMtSettings", async (id) => await createGisMtView(id));
        this.router.register("serverSettings", async (id) => await createServerSettingsView(id));
        this.router.register("logs", async (id) => await createLogsView(id));
        this.router.register("softwareUpdates", async (id) => await createSoftwareUpdatesListView(id));
        this.router.register("instanceMonitoring", async (id) => await createInstanceListView(id));
        this.router.register("instanceGroups", async (id) => await createInstanceGroupListView(id));
        this.router.register("settingsSchemas", async (id) => await createSettingsSchemaListView(id));
        this.router.register("organizations", async (id) => await createOrganizationListView(id));
        this.router.register("markCheckStatistics", async (id) => await createMarkCheckStatisticsListView(id));
        this.router.register("crptViolations", async (id) => await createCrptViolationsListView(id));
        this.router.register("vetis", async (id) => await createVetisView(id));
        this.router.register("etrn", async (id) => await createEtrnView(id));
        this.router.register("telegramBotSettings", async (id) => await createAlertSettingsView(id));
        this.router.register("service", async (id) => await createServiceView(id));
        this.router.register("usersList", async (id) => await createUsersListView(id));
    }

    isMobile = () => window.innerWidth <= 768 || /Android|webOS|iPhone|iPad|iPod|BlackBerry|IEMobile|Opera Mini/i.test(navigator.userAgent);

    createBlankLayout() {
        return createLayout({
            rows: [
                { id: this.bodyId }
            ]
        });
    }

    createMainLayout() {
        const mainSidebar = new Sidebar({
            items: visibleMenuItems(MENU_ITEMS, false, false, false, AuthService.getRole()),
            onSelect: (id) => this.open(id),
            logo: "../../img/logo.svg",
            logoText: "FMU-API-CENTRAL"
        }).getView();

        const topToolbar = createTopToolbarWithLogout("FMU-API-CENTRAL",
            this.handleLogout.bind(this),
            AuthService.getServerUrl());

        const mainBody = {
            rows: [
                topToolbar,

                {
                    id: this.bodyId
                }
            ]
        }

        // Раскладка помечена responsive, иначе Webix растягивает её шире окна. Прятать ячейки
        // при этом нельзя: первой он прячет меню, и на узком окне пропадают все разделы.
        mainSidebar.responsiveCell = false;
        mainBody.responsiveCell = false;

        const layout = this.isMobile()
            ?
            {
                cols: [
                    mainBody,
                    mainSidebar
                ]
            }
            :
            {
                cols: [
                    mainSidebar,
                    mainBody
                ]
            };

        return createLayout(layout);


        // return createLayout({
        //     rows: [
        //         createToolbarWithLogout("Fmu-Api-Central", this.handleLogout.bind(this), AuthService.getServerUrl()),
        //         {
        //             cols: [
        //                 createSidebar(
        //                     Object.values(MENU_ITEMS),
        //                     (id) => this.router.navigate(id, this.bodyId)
        //                 ),
        //                 { id: this.bodyId }
        //             ]
        //         }
        //     ]
        // });
    }

    async handleLogout() {
        await AuthService.logout();
        location.reload();
    }

    async showAuthWindow() {
        webix.ui(await createAuthView(() => this.switchToMainApp())).show();
    }

    switchToMainApp() {
        const rootLayout = $$('root');
        if (rootLayout) {
            rootLayout.destructor();
        }
        this.initMainApp();
    }

    open(id) {
        const role = AuthService.getRole();
        this.router.navigate(canSeeMenu(role, id) ? id : homeMenu(role), this.bodyId);
    }

    initMainApp() {
        webix.ui(this.createMainLayout());
        this.open(homeMenu(AuthService.getRole()));
        syncVetisMenu();
        syncEtrnMenu();
        syncGisMtMenu();
        AuthService.startTokenRefreshTimer();
    }

    async checkAndRefreshToken() {
        if (!AuthService.getToken()) {
            return false;
        }

        if (AuthService.isTokenExpired()) {
            try {
                await AuthService.refreshToken();
            } catch (error) {
                console.error('Ошибка обновления токена:', error);
                return false;
            }
        }

        return true;
    }

    async showLoginScreen() {
        webix.ui(this.createBlankLayout());
        await this.showAuthWindow();
    }

    async init() {
        InitProxy();
        webix.ready(async () => {
            const isAuthenticated = await this.checkAndRefreshToken();
            
            if (isAuthenticated) {
                this.initMainApp();
            } else {
                await this.showLoginScreen();
            }

            this.setupWindowResizeHandler();
        });
    }

    setupWindowResizeHandler() {
        webix.event(window, "resize", () => {
            const root = $$("root");
            const body = $$(this.bodyId);
            root.$setSize(window.innerWidth, window.innerHeight);
        });
    }
}

const app = new App();
app.init();