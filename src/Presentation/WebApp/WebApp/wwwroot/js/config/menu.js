export const MENU_ITEMS = {
    INSTANCE_MONITORING: {
        id: "instanceMonitoring",
        value: "Мониторинг fmu-api",
        icon: "mdi mdi-monitor-dashboard"
    },
    MARK_CHECK_STATISTICS: {
        id: "markCheckStatistics",
        value: "Статистика проверок",
        icon: "mdi mdi-table-chart"
    },
    CRPT_VIOLATIONS: {
        id: "crptViolations",
        value: "Отклонения ЧЗ",
        icon: "mdi mdi-frame-exclamation"
    },
    GIS_MT: {
        id: "gisMtSettings",
        value: "ГИС МТ",
        icon: "mdi mdi-honest-sign",
        requiresGisMt: true
    },
    VETIS: {
        id: "vetis",
        value: "Ветис",
        icon: "mdi mdi-vetis",
        requiresVetis: true
    },
    ETRN: {
        id: "etrn",
        value: "ЭТрН",
        icon: "mdi mdi-truck",
        requiresEtrn: true
    },
    INSTANCE_GROUPS: {
        id: "instanceGroups",
        value: "Группы инстансов",
        icon: "mdi mdi-folder"
    },
    SETTINGS_SCHEMAS: {
        id: "settingsSchemas",
        value: "Схемы настроек",
        icon: "mdi mdi-developer-mode-tv"
    },
    ORGANIZATIONS: {
        id: "organizations",
        value: "Организации",
        icon: "mdi mdi-domain"
    },
    TELEGRAM_BOT_SETTINGS: {
        id: "telegramBotSettings",
        value: "Оповещения",
        icon: "mdi mdi-telegram"
    },
    SOFTWARE_UPDATES: {
        id: "softwareUpdates",
        value: "Обновления fmu-api",
        icon: "mdi mdi-file-document"
    },
    SERVER: {
        id: "serverSettings",
        value: "Настройки сервера",
        icon: "mdi mdi-server"
    },
    COUCHDB: {
        id: "couchDbSettings",
        value: "CouchDB",
        icon: "mdi mdi-database"
    },
    LOGS: {
        id: "logs",
        value: "Логи работы",
        icon: "mdi mdi-file-log"
    },
    USERS: {
        id: "usersList",
        value: "Пользователи",
        icon: "mdi mdi-accounts"
    },
    SERVICE: {
        id: "service",
        value: "Сервис",
        icon: "mdi mdi-engineering"
    },
    INFO: {
        id: "information",
        value: "Информация",
        icon: "mdi mdi-information"
    },
};

// Вспомогательная функция для получения плоского списка всех ID
export const getAllMenuIds = () => {
    const ids = [];
    Object.values(MENU_ITEMS).forEach(item => {
        ids.push(item.id);
        if (item.data) {
            item.data.forEach(subItem => ids.push(subItem.id));
        }
    });
    return ids;
};

// Вспомогательная функция для получения пути к элементу меню
export const getMenuPath = (id) => {
    for (const [section, item] of Object.entries(MENU_ITEMS)) {
        if (item.id === id) return [section];
        if (item.data) {
            const subItem = item.data.find(sub => sub.id === id);
            if (subItem) return [section, subItem.id];
        }
    }
    return null;
};
