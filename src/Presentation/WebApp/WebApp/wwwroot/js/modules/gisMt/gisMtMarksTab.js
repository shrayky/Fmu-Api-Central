import gisMtService from "../../services/gisMtService.js";
import { dateOnly, dateTime } from "./gisMtFormat.js";
import { fillOrganizations, groupOptions, loadOrganizations } from "./gisMtOrganizations.js";
import { ALL_FILTER_VALUE, fillDependentSelect, filterValue } from "../../utils/organizationFilter.js";
import { VetisPagedTable } from "../vetis/vetisPagedTable.js";
import { expiredReportMenu } from "./gisMtExpiredReport.js";
import { openExpiredReport } from "./gisMtExpiredReportWindow.js";

const TABLE_ID = "gisMtMarksTable";
const CHOICES = [
    { id: "all", value: "Все" },
    { id: "yes", value: "Да" },
    { id: "no", value: "Нет" }
];

export function marksBody(view) {
    view._marksTable = new VetisPagedTable({
        id: TABLE_ID,
        fetchPage: (filters, bookmark, limit) => gisMtService.marks(filters, bookmark, limit),
        onOpen: () => {},
        bookmark: true
    });

    return {
        rows: [
            {
                padding: { left: 10, right: 10, top: 10 },
                rows: [
                    {
                        cols: [
                            {
                                view: "richselect",
                                id: view.NAMES.marksInn,
                                label: view.LABELS.organization,
                                labelWidth: 120,
                                width: 360,
                                options: [],
                                on: {
                                    onChange: async () => {
                                        await fillGroups(view);
                                        await loadMarks(view);
                                    }
                                }
                            },
                            {
                                view: "richselect",
                                id: view.NAMES.marksGroup,
                                label: view.LABELS.productGroup,
                                labelWidth: 140,
                                width: 320,
                                options: groupOptions([]),
                                on: {
                                    onChange: () => loadMarks(view)
                                }
                            },
                            {
                                view: "text",
                                id: view.NAMES.marksSearch,
                                width: 260,
                                placeholder: view.LABELS.markSearchHint,
                                clear: true,
                                keyPressTimeout: 400,
                                on: {
                                    onTimedKeyPress: () => loadMarks(view)
                                }
                            },
                            {
                                view: "menu",
                                id: "gisMtMarksReports",
                                autowidth: true,
                                type: { subsign: true },
                                data: [expiredReportMenu(view.LABELS)],
                                on: {
                                    onMenuItemClick: (id) => openExpiredReport(view, id)
                                }
                            },
                            {}
                        ]
                    },
                    {
                        cols: [
                            {
                                view: "select",
                                id: view.NAMES.marksExpired,
                                label: view.LABELS.expired,
                                labelWidth: 100,
                                width: 200,
                                options: CHOICES,
                                value: "all",
                                on: {
                                    onChange: () => loadMarks(view)
                                }
                            },
                            {
                                view: "select",
                                id: view.NAMES.marksIntroduced,
                                label: view.LABELS.introduced,
                                labelWidth: 100,
                                width: 200,
                                options: CHOICES,
                                value: "all",
                                on: {
                                    onChange: () => loadMarks(view)
                                }
                            },
                            {}
                        ]
                    }
                ]
            },
            view._marksTable.config([
                { id: "name", header: view.LABELS.markName, fillspace: true },
                // Webix рисует ячейку как разметку, а в КМ встречаются &, < и >.
                {
                    id: "cis",
                    header: view.LABELS.km,
                    width: 280,
                    template: (row) => webix.template.escape(String(row.cis ?? ""))
                },
                { id: "status", header: view.LABELS.markStatus, width: 140 },
                { id: "expireDate", header: view.LABELS.expireDate, width: 130, template: (row) => dateOnly(row.expireDate) },
                { id: "infoLoadedAt", header: view.LABELS.loadedAt, width: 150, template: (row) => dateTime(row.infoLoadedAt) }
            ])
        ],
        on: {
            onShow: () => loadMarks(view)
        }
    };
}

/**
 * Список товарных групп для отбора: у выбранной организации — её группы, без выбора — все открытые.
 */
async function fillGroups(view) {
    const organizations = await loadOrganizations(view);
    const inn = String($$(view.NAMES.marksInn)?.getValue() || "");
    const groups = new Map();

    for (const organization of organizations) {
        if (inn && inn !== ALL_FILTER_VALUE && organization.id !== inn)
            continue;

        for (const group of organization.groups ?? [])
            groups.set(group.id, group.value);
    }

    fillDependentSelect(view.NAMES.marksGroup, [
        { id: ALL_FILTER_VALUE, value: view.LABELS.allGroups },
        ...[...groups].map(([id, value]) => ({ id, value }))
    ], {
        keep: String($$(view.NAMES.marksGroup)?.getValue() || ""),
        wrap: groupOptions
    });
}

/**
 * Перезагружает страницу остатков с текущими отборами. Первая страница и догрузка идут из таблицы.
 */
export async function loadMarks(view) {
    const organizationInn = await fillOrganizations(view, view.NAMES.marksInn, view.LABELS.allOrganizations);
    await fillGroups(view);

    const filters = {
        organizationInn,
        productGroup: filterValue(view.NAMES.marksGroup),
        search: String($$(view.NAMES.marksSearch)?.getValue() || "").trim(),
        expired: $$(view.NAMES.marksExpired)?.getValue() || "all",
        introduced: $$(view.NAMES.marksIntroduced)?.getValue() || "all"
    };

    return view._marksTable.reload(filters);
}
