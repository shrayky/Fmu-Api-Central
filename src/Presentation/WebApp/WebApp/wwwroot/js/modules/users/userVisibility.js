/**
 * Вкладки видимости пользователя в карточке.
 *
 * Вкладка показывает таблицу-исключение: пока она пуста, пользователю видны все
 * записи справочника. Подсказка под таблицей говорит об этом прямо, а заполненная
 * таблица оставляет подсказку пустой. Место под подсказку занято всегда, иначе её
 * появление перекраивает окно с автовысотой.
 *
 * Вкладки стоят слева. Отдельного вертикального TabView в Webix нет, поэтому
 * полоса вкладок собрана из Sidebar и Multiview: первый переключает второй.
 */
export function visibilityHint(tab, count) {
    return count === 0 ? tab.emptyHint : "";
}

export function visibilityTabs(view, editedData = {}) {
    const tabs = [
        {
            id: "organizations",
            title: view.LABELS.organizations,
            tableId: view.NAMES.organizations,
            hintId: view.NAMES.organizationsHint,
            pickTitle: view.LABELS.pickOrganization,
            emptyHint: view.LABELS.allOrganizationsVisible,
            rows: editedData.organizationIds,
            directory: () => view._organizations
        },
        {
            id: "groups",
            title: view.LABELS.groups,
            tableId: view.NAMES.groups,
            hintId: view.NAMES.groupsHint,
            pickTitle: view.LABELS.pickGroup,
            emptyHint: view.LABELS.allGroupsVisible,
            rows: editedData.instanceGroupIds,
            directory: () => view._groups
        }
    ];

    return {
        tabs,
        body: {
            cols: [
                {
                    view: "sidebar",
                    id: view.NAMES.visibilityTabs,
                    width: 240,
                    borderless: true,
                    data: tabs.map((tab) => ({ id: tab.id, value: tab.title })),
                    on: {
                        onAfterSelect: (id) => view.showVisibilityTab(id)
                    }
                },
                {
                    view: "multiview",
                    id: view.NAMES.visibilityPanels,
                    animate: false,
                    cells: tabs.map((tab) => visibilityPanel(view, tab))
                }
            ]
        }
    };
}

function visibilityPanel(view, tab) {
    const rows = (tab.rows || []).filter(Boolean).map((id) => ({ id, name: id }));
    const hint = visibilityHint(tab, rows.length);

    return {
        id: tab.id,
        padding: { left: 10, right: 10, top: 6, bottom: 6 },
        rows: [
            {
                cols: [
                    {
                        view: "button",
                        value: view.LABELS.add,
                        width: 140,
                        click: () => view.addVisibilityRow(tab)
                    },
                    {
                        view: "button",
                        value: view.LABELS.remove,
                        width: 140,
                        click: () => view.removeVisibilityRow(tab)
                    },
                    {}
                ]
            },
            {
                view: "datatable",
                id: tab.tableId,
                height: 160,
                select: "row",
                columns: [
                    {
                        id: "name",
                        header: view.LABELS.column,
                        fillspace: true,
                        template: (row) => webix.template.escape(row.name ?? "")
                    }
                ],
                data: rows
            },
            {
                view: "template",
                id: tab.hintId,
                css: "user-visibility-hint",
                borderless: true,
                height: 26,
                template: hint
            }
        ]
    };
}
