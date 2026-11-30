import gisMtService from "../../services/gisMtService.js";
import { groupOptions, loadOrganizations } from "./gisMtOrganizations.js";
import { ALL_FILTER_VALUE, fillDependentSelect, filterValue } from "../../utils/organizationFilter.js";
import { VetisPagedTable } from "../vetis/vetisPagedTable.js";

const TABLE_ID = "gisMtCatalogTable";

export function catalogBody(view) {
    view._catalogTable = new VetisPagedTable({
        id: TABLE_ID,
        fetchPage: (filters, skip, limit) => gisMtService.catalog(filters, skip, limit),
        onOpen: () => {}
    });

    return {
        rows: [
            {
                view: "toolbar",
                elements: [
                    {
                        view: "text",
                        id: view.NAMES.catalogGtin,
                        width: 260,
                        placeholder: view.LABELS.catalogSearchHint,
                        clear: true,
                        on: {
                            onTimedKeyPress: () => loadCatalog(view)
                        }
                    },
                    {
                        view: "richselect",
                        id: view.NAMES.catalogGroup,
                        width: 280,
                        value: ALL_FILTER_VALUE,
                        options: [{ id: ALL_FILTER_VALUE, value: view.LABELS.allGroups }],
                        on: {
                            onChange: () => loadCatalog(view)
                        }
                    },
                    {}
                ]
            },
            view._catalogTable.config([
                { id: "gtin", header: view.LABELS.gtin, width: 170 },
                { id: "name", header: view.LABELS.markName, fillspace: true },
                { id: "productGroupName", header: view.LABELS.productGroup, width: 240 }
            ])
        ],
        on: {
            onShow: () => loadCatalog(view)
        }
    };
}

export async function loadCatalog(view) {
    const organizations = await loadOrganizations(view);
    const groups = new Map();
    for (const organization of organizations) {
        for (const group of organization.groups || []) {
            groups.set(group.id, group.value);
        }
    }

    fillDependentSelect(view.NAMES.catalogGroup, [
        { id: ALL_FILTER_VALUE, value: view.LABELS.allGroups },
        ...[...groups].map(([id, value]) => ({ id, value }))
    ], {
        keep: String($$(view.NAMES.catalogGroup)?.getValue() || ""),
        wrap: groupOptions
    });

    const filters = {
        gtin: String($$(view.NAMES.catalogGtin)?.getValue() || "").trim(),
        productGroup: filterValue(view.NAMES.catalogGroup)
    };

    return view._catalogTable.reload(filters);
}
