import { infoHtml, openVetisWindow } from "../vetis/vetisWindow.js";
import { reportPreamble } from "./reportText.js";

const WINDOW_ID = "reportWindow";
const HEADER_ID = "reportWindowHeader";
const TABLE_ID = "reportWindowTable";
const PDF_ID = "reportWindowPdf";
const CSV_ID = "reportWindowCsv";

/**
 * Окно уже собранного отчёта: шапка, одна таблица, PDF и CSV.
 * Загрузки здесь нет — строки приходят готовыми, отменять нечего.
 */
export function openReport({ title, headerLines, columns, rows, filename }) {
    const lines = headerLines || [];
    const data = rows || [];

    const dialog = openVetisWindow({
        id: WINDOW_ID,
        title,
        fill: true,
        body: {
            rows: [
                {
                    view: "template",
                    id: HEADER_ID,
                    height: Math.max(48, lines.filter(([, value]) => value).length * 22),
                    borderless: true,
                    template: infoHtml(lines)
                },
                {
                    view: "datatable",
                    id: TABLE_ID,
                    columns,
                    data
                },
                {
                    cols: [
                        { view: "button", id: PDF_ID, value: "PDF", width: 120, click: () => save("pdf") },
                        { view: "button", id: CSV_ID, value: "CSV", width: 120, click: () => save("csv") },
                        {}
                    ]
                }
            ]
        }
    });

    const savePdf = () => {
        if (!$$(WINDOW_ID))
            return false;

        save("pdf");
        return false;
    };
    webix.UIManager.addHotKey("alt+enter", savePdf, null);
    dialog.attachEvent("onDestruct", () => webix.UIManager.removeHotKey("alt+enter", savePdf));

    function save(format) {
        const table = $$(TABLE_ID);
        if (!table)
            return;

        const options = {
            filename,
            docHeader: { text: reportPreamble(lines), textAlign: "left" }
        };
        if (format === "pdf")
            webix.toPDF(table, { ...options, autowidth: true, filterHTML: true });
        else
            webix.toCSV(table, options);
    }
}
