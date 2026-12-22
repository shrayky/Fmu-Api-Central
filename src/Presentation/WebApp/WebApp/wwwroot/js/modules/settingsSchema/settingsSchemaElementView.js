import { Text, Number as NumberField, CheckBox, TimePicker } from '../../utils/ui.js';
import { formatTime, parseTime } from '../../utils/time.js';
import { newUuid } from '../../utils/uuid.js';
import settingsSchemaService from '../../services/settingsSchemaService.js';
import { hasGroupSetting } from './hasGroupSetting.js';
import { missingProductGroups } from './missingProductGroups.js';

class SettingsSchemaElementView {
    constructor() {
        this.elementId = "";
        this.defaults = null;
        this._hotkeys = null;

        this.LABELS = {
            formTitle: "Схема настроек",
            name: "Имя схемы",
            invalidNameMessage: "заполните поле",
            timeouts: "Таймауты",
            cdnRequestTimeout: "Загрузка списка CDN, сек",
            checkMarkRequestTimeout: "Проверка марки в ЧЗ, сек",
            checkInternetConnectionTimeout: "Проверка доступа в интернет, сек",
            syncWithTsPiot: "Синхронизировать таймауты с ТС ПИОТ",
            saleControl: "Контроль продаж",
            checkMarkingRequiredByEan: "Проверять обязательность маркировки по EAN",
            recheckRequestedMarksEnabled: "Повторно проверять статус марок, запрошенных за последние 24 часа",
            recheckRequestedMarksTime: "Время проверки",
            mappings: "Товарные группы",
            atolCode: "Код Атол",
            trueApiGroupId: "Код ЧЗ",
            mappingName: "Название",
            checkSmp: "ЕМЦ",
            checkMrp: "Контроль МРЦ",
            checkExpireDate: "Срок годности",
            haveExpireDate: "Есть срок годности",
            forbidSaleByExpireDate: "Запрет продажи по сроку",
            help: "?",
            helpTitle: "Флажки товарных групп",
            addMapping: "Добавить",
            pickTitle: "Добавить товарную группу",
            nothingToAdd: "Больше нечего добавить",
            removeMapping: "Удалить",
            fillDefaults: "Заполнить по умолчанию",
            onlyWithSettings: "Только с настройкой",
            hosts: "Хосты пинга",
            host: "Хост",
            addHost: "Добавить",
            removeHost: "Удалить",
            updateSchedule: "Расписание обновления",
            individualSchedule: "Индивидуальное расписание",
            schedulerTitle: "Расписание загрузки обновлений",
            schedulerTip: "если список пуст, обновление доступно в любое время",
            beginTime: "Начало",
            endTime: "Окончание",
            addInterval: "Добавить",
            removeInterval: "Удалить",
            removeAllIntervals: "Удалить все",
            newInterval: "Новый интервал",
            editInterval: "Интервал",
            saveInterval: "Сохранить",
            timeRequired: "Укажите время начала и окончания интервала",
            invalidInterval: "Время начала должно быть меньше времени окончания",
            createButton: "Сохранить",
            cancelButton: "Отмена"
        };

        this.NAMES = {
            windowId: "settingsSchemaWindow",
            saveButton: "settingsSchemaSave",
            cancelButton: "settingsSchemaCancel",
            pickWindow: "settingsSchemaGroupPick",
            pickTable: "settingsSchemaGroupPickTable",
            pickAddButton: "settingsSchemaGroupPickAdd",
            pickCancelButton: "settingsSchemaGroupPickCancel",
            formId: "settingsSchemaElement",
            name: "settingsSchemaName",
            cdnRequestTimeout: "settingsSchemaCdnTimeout",
            checkMarkRequestTimeout: "settingsSchemaCheckMarkTimeout",
            checkInternetConnectionTimeout: "settingsSchemaInternetTimeout",
            syncWithTsPiot: "settingsSchemaSyncWithTsPiot",
            checkMarkingRequiredByEan: "settingsSchemaCheckMarkingRequiredByEan",
            recheckRequestedMarksEnabled: "settingsSchemaRecheckRequestedMarksEnabled",
            recheckRequestedMarksTime: "settingsSchemaRecheckRequestedMarksTime",
            mappingTable: "settingsSchemaMappingTable",
            onlyWithSettings: "settingsSchemaOnlyWithSettings",
            hostsTable: "settingsSchemaHostsTable",
            helpWindow: "settingsSchemaMappingHelp",
            individualSchedule: "settingsSchemaIndividualSchedule",
            scheduleTable: "settingsSchemaScheduleTable",
            scheduleAdd: "settingsSchemaScheduleAdd",
            scheduleDelete: "settingsSchemaScheduleDelete",
            scheduleDeleteAll: "settingsSchemaScheduleDeleteAll",
            scheduleWindow: "settingsSchemaScheduleWindow",
            scheduleBeginTime: "settingsSchemaScheduleBeginTime",
            scheduleEndTime: "settingsSchemaScheduleEndTime",
            scheduleSave: "settingsSchemaScheduleSave",
            scheduleCancel: "settingsSchemaScheduleCancel"
        };

        webix.html.addStyle(
            "#settingsSchemaMappingTable .webix_ss_header .webix_hcell{line-height:48px;}" +
            ".pg-header-twoline{display:flex;flex-direction:column;justify-content:center;" +
            "line-height:18px !important;white-space:normal;text-align:center;height:48px;box-sizing:border-box;}" +
            ".pg-help .webix_template{padding:14px 16px;line-height:1.45;}" +
            ".pg-help-item{margin-bottom:16px;}" +
            ".pg-help-title{font-weight:600;}" +
            ".pg-help-when{margin:2px 0 4px;opacity:0.75;}",
            "pg-header-twoline"
        );
    }

    async showDialog(editedData = {}, onSuccess, onClose) {
        this.elementId = editedData.id || newUuid();
        this.defaults = await this._loadDefaults();

        const timeouts = editedData.httpRequestTimeouts || this.defaults.httpRequestTimeouts || {};
        const mappings = (editedData.gisMtProductMappings && editedData.gisMtProductMappings.length > 0)
            ? editedData.gisMtProductMappings
            : (this.defaults.gisMtProductMappings || []);
        const hosts = editedData.hostsToPing || [];
        const saleControl = editedData.saleControl || this.defaults.saleControl || {};
        const checkMarkingRequiredByEan = saleControl.checkMarkingRequiredByEan !== false;
        const recheckRequestedMarksEnabled = saleControl.recheckRequestedMarksEnabled === true;
        const recheckRequestedMarksTime = parseTime(saleControl.recheckRequestedMarksTime || "10:00:00");
        const updateSchedule = editedData.updateSchedule || this.defaults.updateSchedule || {};
        const individualSchedule = updateSchedule.individualSchedule === true;
        const scheduleRows = this._scheduleRows(updateSchedule.schedulerUpdateDownload || []);

        if ($$(this.NAMES.windowId)) {
            $$(this.NAMES.windowId).destructor();
        }

        webix.ui({
            view: "window",
            id: this.NAMES.windowId,
            modal: true,
            width: 1200,
            position: "center",
            head: this.LABELS.formTitle,
            on: {
                onDestruct: () => {
                    const pick = $$(this.NAMES.pickWindow);
                    if (pick)
                        pick.destructor();
                    const scheduleWindow = $$(this.NAMES.scheduleWindow);
                    if (scheduleWindow)
                        scheduleWindow.destructor();
                    this._clearHotkeys();
                }
            },
            body: {
                view: "form",
                id: this.NAMES.formId,
                elements: [
                    Text(
                        this.LABELS.name,
                        this.NAMES.name,
                        editedData.name,
                        { required: true, invalidMessage: this.LABELS.invalidNameMessage }
                    ),
                    {
                        view: "tabview",
                        height: 520,
                        cells: [
                            {
                                header: this.LABELS.timeouts,
                                body: {
                                    rows: [
                                        NumberField(this.LABELS.cdnRequestTimeout, this.NAMES.cdnRequestTimeout, timeouts.cdnRequestTimeout ?? 15, "11"),
                                        NumberField(this.LABELS.checkMarkRequestTimeout, this.NAMES.checkMarkRequestTimeout, timeouts.checkMarkRequestTimeout ?? 2, "11"),
                                        NumberField(this.LABELS.checkInternetConnectionTimeout, this.NAMES.checkInternetConnectionTimeout, timeouts.checkInternetConnectionTimeout ?? 15, "1111"),
                                        CheckBox(this.LABELS.syncWithTsPiot, this.NAMES.syncWithTsPiot, {
                                            value: timeouts.syncWithTsPiot !== false
                                        }),
                                        {}
                                    ]
                                }
                            },
                            {
                                header: this.LABELS.saleControl,
                                body: {
                                    rows: [
                                        CheckBox(this.LABELS.checkMarkingRequiredByEan, this.NAMES.checkMarkingRequiredByEan, {
                                            value: checkMarkingRequiredByEan
                                        }),
                                        {
                                            cols: [
                                                CheckBox(this.LABELS.recheckRequestedMarksEnabled, this.NAMES.recheckRequestedMarksEnabled, {
                                                    value: recheckRequestedMarksEnabled,
                                                    on: {
                                                        onChange: (enabled) => {
                                                            const timeField = $$(this.NAMES.recheckRequestedMarksTime);
                                                            if (!timeField)
                                                                return;
                                                            if (enabled)
                                                                timeField.enable();
                                                            else
                                                                timeField.disable();
                                                        }
                                                    }
                                                }),
                                                TimePicker(
                                                    this.LABELS.recheckRequestedMarksTime,
                                                    this.NAMES.recheckRequestedMarksTime,
                                                    recheckRequestedMarksTime,
                                                    {
                                                        disabled: !recheckRequestedMarksEnabled,
                                                        labelPosition: "left",
                                                        labelWidth: 130,
                                                        width: 280
                                                    }
                                                ),
                                                {}
                                            ]
                                        },
                                        {}
                                    ]
                                }
                            },
                            {
                                header: this.LABELS.mappings,
                                body: {
                                    rows: [
                                        this._mappingToolbar(),
                                        this._mappingTable(mappings)
                                    ]
                                }
                            },
                            {
                                header: this.LABELS.hosts,
                                body: {
                                    rows: [
                                        this._hostsToolbar(),
                                        this._hostsTable(hosts)
                                    ]
                                }
                            },
                            {
                                header: this.LABELS.updateSchedule,
                                body: {
                                    rows: [
                                        CheckBox(this.LABELS.individualSchedule, this.NAMES.individualSchedule, {
                                            value: individualSchedule,
                                            on: {
                                                onChange: (enabled) => this._applyScheduleEnabled(!!enabled)
                                            }
                                        }),
                                        {
                                            view: "template",
                                            borderless: true,
                                            autoheight: true,
                                            template: `${this.LABELS.schedulerTitle} <span style="font-style:italic;font-size:smaller">(${this.LABELS.schedulerTip})</span>`
                                        },
                                        this._scheduleToolbar(individualSchedule),
                                        this._scheduleTable(scheduleRows, individualSchedule)
                                    ]
                                }
                            }
                        ]
                    },
                    this._createButtons(onSuccess, onClose)
                ]
            }
        }).show();

        this._setHotkeys(this._schemaHotkeys());

        setTimeout(() => {
            const nameField = $$(this.NAMES.name);
            if (nameField) {
                nameField.focus();
            }
        }, 100);
    }

    _mappingToolbar() {
        return {
            view: "toolbar",
            borderless: true,
            elements: [
                {
                    view: "button",
                    value: this.LABELS.addMapping,
                    width: 120,
                    click: () => this._addMapping()
                },
                {
                    view: "button",
                    value: this.LABELS.removeMapping,
                    width: 120,
                    click: () => this._removeMapping()
                },
                {
                    view: "button",
                    value: this.LABELS.fillDefaults,
                    width: 200,
                    click: () => this._fillDefaults()
                },
                {
                    view: "toggle",
                    id: this.NAMES.onlyWithSettings,
                    label: this.LABELS.onlyWithSettings,
                    offLabel: this.LABELS.onlyWithSettings,
                    onLabel: this.LABELS.onlyWithSettings,
                    width: 190,
                    on: {
                        onChange: () => this._applyMappingFilter()
                    }
                },
                {
                    view: "button",
                    value: this.LABELS.help,
                    width: 40,
                    click: () => this._openHelpWindow()
                },
                {}
            ]
        };
    }

    _mappingTable(mappings) {
        return {
            view: "datatable",
            id: this.NAMES.mappingTable,
            editable: true,
            select: "row",
            height: 420,
            columns: [
                { id: "atolCode", header: this.LABELS.atolCode, width: 110, editor: "text", sort: "int" },
                { id: "trueApiGroupId", header: this.LABELS.trueApiGroupId, width: 110, editor: "text", sort: "int" },
                { id: "name", header: this.LABELS.mappingName, fillspace: true, editor: "text" },
                {
                    id: "checkSmp",
                    header: this.LABELS.checkSmp,
                    width: 70,
                    template: "{common.checkbox()}",
                    checkValue: true,
                    uncheckValue: false
                },
                {
                    id: "checkMrp",
                    header: { text: "Контроль<br>МРЦ", css: "pg-header-twoline" },
                    width: 90,
                    css: { "text-align": "center" },
                    template: "{common.checkbox()}",
                    checkValue: true,
                    uncheckValue: false
                },
                {
                    id: "checkExpireDate",
                    header: { text: "Срок<br>годности", css: "pg-header-twoline" },
                    width: 90,
                    css: { "text-align": "center" },
                    template: "{common.checkbox()}",
                    checkValue: true,
                    uncheckValue: false
                },
                {
                    id: "haveExpireDate",
                    header: { text: "Есть срок<br>годности", css: "pg-header-twoline" },
                    width: 90,
                    css: { "text-align": "center" },
                    template: "{common.checkbox()}",
                    checkValue: true,
                    uncheckValue: false
                },
                {
                    id: "forbidSaleByExpireDate",
                    header: { text: "Запрет продажи<br>по сроку", css: "pg-header-twoline" },
                    width: 120,
                    css: { "text-align": "center" },
                    template: "{common.checkbox()}",
                    checkValue: true,
                    uncheckValue: false
                }
            ],
            headerRowHeight: 56,
            checkboxRefresh: true,
            data: mappings.map((row) => this._toRow(row)),
            on: {
                onAfterEditStop: (state, editor) => this._onMappingEdited(state, editor),
                onCheck: () => this._applyMappingFilter()
            }
        };
    }

    _toRow(row) {
        const atolCode = this._toInt(row.atolCode);
        return {
            id: atolCode || webix.uid(),
            atolCode,
            trueApiGroupId: this._toInt(row.trueApiGroupId),
            name: row.name || "",
            checkSmp: !!row.checkSmp,
            checkMrp: !!row.checkMrp,
            checkExpireDate: !!row.checkExpireDate,
            haveExpireDate: !!row.haveExpireDate,
            forbidSaleByExpireDate: !!row.forbidSaleByExpireDate
        };
    }

    _toInt(value) {
        const parsed = parseInt(value, 10);
        return Number.isNaN(parsed) ? 0 : parsed;
    }

    _addMapping() {
        const missing = missingProductGroups(
            this.defaults?.gisMtProductMappings || [],
            this._takenAtolCodes()
        );
        if (missing.length === 0) {
            webix.message(this.LABELS.nothingToAdd);
            return;
        }

        this._openGroupPick(missing);
    }

    _takenAtolCodes() {
        const table = $$(this.NAMES.mappingTable);
        const codes = [];
        if (!table)
            return codes;

        table.data.each((item) => {
            const code = this._toInt(item.atolCode);
            if (code)
                codes.push(code);
        }, null, true);

        return codes;
    }

    _openGroupPick(rows) {
        if ($$(this.NAMES.pickWindow))
            $$(this.NAMES.pickWindow).destructor();

        this._setHotkeys(this._pickHotkeys());

        webix.ui({
            view: "window",
            id: this.NAMES.pickWindow,
            modal: true,
            width: 640,
            position: "center",
            head: this.LABELS.pickTitle,
            on: {
                onDestruct: () => this._restoreSchemaHotkeys()
            },
            body: {
                rows: [
                    {
                        view: "datatable",
                        id: this.NAMES.pickTable,
                        select: "row",
                        multiselect: "touch",
                        height: 360,
                        columns: [
                            { id: "atolCode", header: this.LABELS.atolCode, width: 110 },
                            { id: "trueApiGroupId", header: this.LABELS.trueApiGroupId, width: 110 },
                            {
                                id: "name",
                                header: this.LABELS.mappingName,
                                fillspace: true,
                                template: (row) => webix.template.escape(row.name ?? "")
                            }
                        ],
                        data: rows.map((row) => this._toRow(row))
                    },
                    {
                        cols: [
                            {},
                            {
                                view: "button",
                                id: this.NAMES.pickAddButton,
                                value: this.LABELS.addMapping,
                                width: 140,
                                click: () => this._confirmGroupPick()
                            },
                            {
                                view: "button",
                                id: this.NAMES.pickCancelButton,
                                value: this.LABELS.cancelButton,
                                width: 140,
                                click: () => $$(this.NAMES.pickWindow).close()
                            }
                        ]
                    }
                ]
            }
        }).show();

        const pick = $$(this.NAMES.pickTable);
        const first = pick?.getFirstId();
        if (first)
            pick.select(first);
    }

    _confirmGroupPick() {
        const pick = $$(this.NAMES.pickTable);
        const raw = pick?.getSelectedId(true);
        const selected = raw == null ? [] : [].concat(raw);
        if (!selected.length)
            return;

        const toggle = $$(this.NAMES.onlyWithSettings);
        if (toggle && toggle.getValue())
            toggle.setValue(0);

        const table = $$(this.NAMES.mappingTable);
        let lastId = null;
        for (const rowId of selected) {
            const item = pick.getItem(rowId);
            if (!item)
                continue;

            const row = this._toRow(item);
            table.add(row);
            lastId = row.id;
        }

        if (lastId) {
            table.select(lastId);
            table.showItem(lastId);
        }

        $$(this.NAMES.pickWindow).close();
    }

    _removeMapping() {
        const table = $$(this.NAMES.mappingTable);
        const selected = table.getSelectedId();
        if (selected) {
            table.remove(selected);
        }
    }

    _hostsToolbar() {
        return {
            view: "toolbar",
            borderless: true,
            elements: [
                {
                    view: "button",
                    value: this.LABELS.addHost,
                    width: 120,
                    click: () => this._addHost()
                },
                {
                    view: "button",
                    value: this.LABELS.removeHost,
                    width: 120,
                    click: () => this._removeHost()
                },
                {}
            ]
        };
    }

    _hostsTable(hosts) {
        return {
            view: "datatable",
            id: this.NAMES.hostsTable,
            editable: true,
            select: "row",
            height: 420,
            columns: [
                { id: "value", header: this.LABELS.host, fillspace: true, editor: "text" }
            ],
            data: hosts.map((row, index) => this._toHostRow(row, index)),
        };
    }

    _toHostRow(row, index) {
        const value = row.value || row.Value || "";
        const id = row.id || row.Id || index + 1;
        return { id, value };
    }

    _addHost() {
        const table = $$(this.NAMES.hostsTable);
        const lastId = table.getLastId();
        const id = lastId ? this._toInt(lastId) + 1 : 1;
        table.add({ id, value: "" });
        table.select(id);
        table.showItem(id);
        table.editCell(id, "value");
    }

    _removeHost() {
        const table = $$(this.NAMES.hostsTable);
        const selected = table.getSelectedId();
        if (selected) {
            table.remove(selected);
        }
    }

    _scheduleToolbar(enabled) {
        return {
            view: "toolbar",
            borderless: true,
            elements: [
                {
                    view: "button",
                    id: this.NAMES.scheduleAdd,
                    value: this.LABELS.addInterval,
                    width: 120,
                    disabled: !enabled,
                    click: () => this._openScheduleForm()
                },
                {
                    view: "button",
                    id: this.NAMES.scheduleDelete,
                    value: this.LABELS.removeInterval,
                    width: 120,
                    disabled: true,
                    click: () => this._removeScheduleInterval()
                },
                {
                    view: "button",
                    id: this.NAMES.scheduleDeleteAll,
                    value: this.LABELS.removeAllIntervals,
                    width: 140,
                    disabled: !enabled,
                    click: () => this._removeAllScheduleIntervals()
                },
                {}
            ]
        };
    }

    _scheduleTable(rows, enabled) {
        return {
            view: "datatable",
            id: this.NAMES.scheduleTable,
            select: "row",
            height: 360,
            disabled: !enabled,
            columns: [
                { id: "beginTime", header: this.LABELS.beginTime, fillspace: true },
                { id: "endTime", header: this.LABELS.endTime, fillspace: true }
            ],
            data: rows,
            on: {
                onAfterSelect: () => {
                    if ($$(this.NAMES.individualSchedule)?.getValue())
                        $$(this.NAMES.scheduleDelete)?.enable();
                },
                onAfterDelete: () => {
                    $$(this.NAMES.scheduleDelete)?.disable();
                },
                onItemDblClick: (id) => this._openScheduleForm(id)
            }
        };
    }

    _scheduleRows(intervals) {
        return intervals.map((row, index) => ({
            id: row.id || index + 1,
            beginTime: row.beginTime || "00:00:00",
            endTime: row.endTime || "00:00:00"
        }));
    }

    _applyScheduleEnabled(enabled = !!$$(this.NAMES.individualSchedule)?.getValue()) {
        const table = $$(this.NAMES.scheduleTable);
        const add = $$(this.NAMES.scheduleAdd);
        const remove = $$(this.NAMES.scheduleDelete);
        const removeAll = $$(this.NAMES.scheduleDeleteAll);

        if (enabled) {
            table?.enable();
            add?.enable();
            removeAll?.enable();
            if (!table?.getSelectedId())
                remove?.disable();
        } else {
            table?.disable();
            add?.disable();
            remove?.disable();
            removeAll?.disable();
        }
    }

    _openScheduleForm(rowId) {
        if (!$$(this.NAMES.individualSchedule)?.getValue())
            return;

        if ($$(this.NAMES.scheduleWindow))
            $$(this.NAMES.scheduleWindow).destructor();

        const table = $$(this.NAMES.scheduleTable);
        const item = rowId != null ? table?.getItem(rowId) : null;

        this._setHotkeys(this._scheduleHotkeys());

        webix.ui({
            view: "window",
            id: this.NAMES.scheduleWindow,
            modal: true,
            width: 520,
            position: "center",
            head: item ? this.LABELS.editInterval : this.LABELS.newInterval,
            on: {
                onDestruct: () => this._restoreSchemaHotkeys()
            },
            body: {
                rows: [
                    {
                        cols: [
                            TimePicker(
                                this.LABELS.beginTime,
                                this.NAMES.scheduleBeginTime,
                                parseTime(item?.beginTime || "00:00:00")
                            ),
                            TimePicker(
                                this.LABELS.endTime,
                                this.NAMES.scheduleEndTime,
                                parseTime(item?.endTime || "23:59:00")
                            )
                        ]
                    },
                    {
                        cols: [
                            {},
                            {
                                view: "button",
                                id: this.NAMES.scheduleSave,
                                value: this.LABELS.saveInterval,
                                width: 140,
                                click: () => this._saveScheduleInterval(rowId)
                            },
                            {
                                view: "button",
                                id: this.NAMES.scheduleCancel,
                                value: this.LABELS.cancelButton,
                                width: 140,
                                click: () => {
                                    $$(this.NAMES.scheduleWindow).close();
                                    this._restoreSchemaHotkeys();
                                }
                            }
                        ]
                    }
                ]
            }
        }).show();
    }

    _saveScheduleInterval(rowId) {
        const beginValue = $$(this.NAMES.scheduleBeginTime)?.getValue();
        const endValue = $$(this.NAMES.scheduleEndTime)?.getValue();

        if (!beginValue || !endValue) {
            webix.message({ text: this.LABELS.timeRequired, type: "error" });
            return;
        }

        const beginTime = formatTime(beginValue);
        const endTime = formatTime(endValue);

        if (beginTime >= endTime) {
            webix.message({ text: this.LABELS.invalidInterval, type: "error" });
            return;
        }

        const table = $$(this.NAMES.scheduleTable);
        if (!table)
            return;

        if (rowId == null) {
            const lastId = table.getLastId();
            const newId = lastId == null ? 1 : this._toInt(lastId) + 1;
            table.add({ id: newId, beginTime, endTime });
        } else {
            table.updateItem(rowId, { id: rowId, beginTime, endTime });
        }

        $$(this.NAMES.scheduleWindow).close();
        this._restoreSchemaHotkeys();
    }

    _removeScheduleInterval() {
        const table = $$(this.NAMES.scheduleTable);
        const selected = table?.getSelectedId();
        if (selected)
            table.remove(selected);
    }

    _removeAllScheduleIntervals() {
        $$(this.NAMES.scheduleTable)?.clearAll();
        $$(this.NAMES.scheduleDelete)?.disable();
    }

    _collectSchedule() {
        const table = $$(this.NAMES.scheduleTable);
        const rows = table?.serialize ? table.serialize() : [];

        return {
            individualSchedule: !!$$(this.NAMES.individualSchedule)?.getValue(),
            schedulerUpdateDownload: rows.map((row, index) => ({
                id: row.id || index + 1,
                beginTime: row.beginTime,
                endTime: row.endTime
            }))
        };
    }

    _fillDefaults() {
        const mappings = this.defaults?.gisMtProductMappings || [];
        const table = $$(this.NAMES.mappingTable);
        table.clearAll();
        table.parse(mappings.map((row) => this._toRow(row)));
        this._applyMappingFilter();
    }

    _applyMappingFilter() {
        const table = $$(this.NAMES.mappingTable);
        if (!table)
            return;

        const onlyWithSettings = !!$$(this.NAMES.onlyWithSettings)?.getValue();
        if (onlyWithSettings)
            table.filter((row) => hasGroupSetting(row));
        else
            table.filter();
    }

    _onMappingEdited(state, editor) {
        if (editor.column !== "atolCode" || state.value === state.old) {
            return;
        }

        const table = $$(this.NAMES.mappingTable);
        const item = table.getItem(editor.row);
        const atolCode = this._toInt(state.value);
        const preset = (this.defaults?.gisMtProductMappings || [])
            .find((row) => this._toInt(row.atolCode) === atolCode);

        if (!item || !preset) {
            return;
        }

        table.updateItem(editor.row, {
            ...item,
            atolCode,
            trueApiGroupId: preset.trueApiGroupId,
            name: preset.name,
            checkSmp: !!preset.checkSmp,
            checkMrp: !!preset.checkMrp,
            checkExpireDate: !!preset.checkExpireDate,
            haveExpireDate: !!preset.haveExpireDate,
            forbidSaleByExpireDate: !!preset.forbidSaleByExpireDate
        });
        this._applyMappingFilter();
    }

    _createButtons(onSuccess, onClose) {
        return {
            cols: [
                {},
                {
                    view: "button",
                    id: this.NAMES.saveButton,
                    value: this.LABELS.createButton,
                    click: () => this._send(onSuccess)
                },
                {
                    view: "button",
                    id: this.NAMES.cancelButton,
                    value: this.LABELS.cancelButton,
                    click: () => {
                        if (onClose) {
                            onClose();
                        }

                        $$(this.NAMES.windowId).close();
                    }
                }
            ]
        };
    }

    async _loadDefaults() {
        try {
            return await settingsSchemaService.defaults();
        } catch {
            return {
                httpRequestTimeouts: {
                    cdnRequestTimeout: 15,
                    checkMarkRequestTimeout: 2,
                    checkInternetConnectionTimeout: 15,
                    syncWithTsPiot: true
                },
                gisMtProductMappings: [],
                hostsToPing: [],
                saleControl: {
                    checkMarkingRequiredByEan: true,
                    recheckRequestedMarksEnabled: false,
                    recheckRequestedMarksTime: "10:00:00"
                },
                updateSchedule: {
                    individualSchedule: false,
                    schedulerUpdateDownload: []
                }
            };
        }
    }

    _collectHosts() {
        const table = $$(this.NAMES.hostsTable);
        const rows = [];
        let index = 1;

        table.data.each((item) => {
            const value = (item.value || "").trim();
            if (!value) {
                return;
            }

            rows.push({
                Id: index,
                Value: value
            });
            index += 1;
        });

        return rows;
    }

    _collectMappings() {
        const table = $$(this.NAMES.mappingTable);
        const rows = [];

        // true — все строки, скрытые фильтром тоже уходят в схему
        table.data.each((item) => {
            const atolCode = this._toInt(item.atolCode);
            if (!atolCode) {
                return;
            }

            rows.push({
                atolCode,
                trueApiGroupId: this._toInt(item.trueApiGroupId),
                name: item.name || "",
                checkSmp: !!item.checkSmp,
                checkMrp: !!item.checkMrp,
                checkExpireDate: !!item.checkExpireDate,
                haveExpireDate: !!item.haveExpireDate,
                forbidSaleByExpireDate: !!item.forbidSaleByExpireDate
            });
        }, null, true);

        return rows;
    }

    async _send(onSuccess) {
        const form = $$(this.NAMES.formId);
        if (!this._validate()) {
            return;
        }

        webix.extend(form, webix.ProgressBar);
        form.showProgress({ type: "icon" });
        form.disable();

        const data = {
            id: this.elementId,
            name: $$(this.NAMES.name).getValue(),
            httpRequestTimeouts: {
                cdnRequestTimeout: this._toInt($$(this.NAMES.cdnRequestTimeout).getValue()) || 15,
                checkMarkRequestTimeout: this._toInt($$(this.NAMES.checkMarkRequestTimeout).getValue()) || 2,
                checkInternetConnectionTimeout: this._toInt($$(this.NAMES.checkInternetConnectionTimeout).getValue()) || 15,
                syncWithTsPiot: !!$$(this.NAMES.syncWithTsPiot).getValue()
            },
            gisMtProductMappings: this._collectMappings(),
            hostsToPing: this._collectHosts(),
            saleControl: {
                checkMarkingRequiredByEan: !!$$(this.NAMES.checkMarkingRequiredByEan).getValue(),
                recheckRequestedMarksEnabled: !!$$(this.NAMES.recheckRequestedMarksEnabled).getValue(),
                recheckRequestedMarksTime: formatTime($$(this.NAMES.recheckRequestedMarksTime).getValue())
            },
            updateSchedule: this._collectSchedule()
        };

        try {
            await settingsSchemaService.create(data);

            if (onSuccess) {
                onSuccess(data);
            }

            $$(this.NAMES.windowId).close();
        } catch (error) {
            webix.message({ text: error.message, type: "error" });
            form.enable();
            form.hideProgress();
        }
    }

    _validate() {
        const name = $$(this.NAMES.name).getValue();
        if (!name || name === "") {
            webix.message({ text: this.LABELS.invalidNameMessage, type: "error" });
            return false;
        }

        return true;
    }

    _schemaHotkeys() {
        return [
            {
                key: "esc",
                handler: () => this._clickHotkeyButton(this.NAMES.cancelButton, this.NAMES.windowId)
            },
            {
                key: "alt+enter",
                handler: () => this._clickHotkeyButton(this.NAMES.saveButton, this.NAMES.windowId)
            }
        ];
    }

    _pickHotkeys() {
        return [
            {
                key: "esc",
                handler: () => this._clickHotkeyButton(this.NAMES.pickCancelButton, this.NAMES.pickWindow)
            },
            {
                key: "alt+enter",
                handler: () => this._clickHotkeyButton(this.NAMES.pickAddButton, this.NAMES.pickWindow)
            }
        ];
    }

    _scheduleHotkeys() {
        return [
            {
                key: "esc",
                handler: () => this._clickHotkeyButton(this.NAMES.scheduleCancel, this.NAMES.scheduleWindow)
            },
            {
                key: "alt+enter",
                handler: () => this._clickHotkeyButton(this.NAMES.scheduleSave, this.NAMES.scheduleWindow)
            }
        ];
    }

    /**
     * Клавиши принадлежат только верхнему окну: свойство hotkey у кнопок
     * регистрируется в UIManager глобально и вложенное окно у окна под ним не отбирает.
     */
    _setHotkeys(handlers) {
        this._clearHotkeys();
        this._hotkeys = handlers;
        handlers.forEach(({ key, handler }) => webix.UIManager.addHotKey(key, handler));
    }

    _clearHotkeys() {
        if (!this._hotkeys)
            return;

        this._hotkeys.forEach(({ key, handler }) => webix.UIManager.removeHotKey(key, handler));
        this._hotkeys = null;
    }

    _restoreSchemaHotkeys() {
        if ($$(this.NAMES.windowId))
            this._setHotkeys(this._schemaHotkeys());
        else
            this._clearHotkeys();
    }

    _clickHotkeyButton(buttonId, windowId) {
        const windowView = $$(windowId);
        if (!windowView || !windowView.isVisible())
            return;

        const button = $$(buttonId);
        if (button && button.isEnabled() && typeof button.config?.click === "function")
            button.config.click();
    }

    _openHelpWindow() {
        const id = this.NAMES.helpWindow;
        if ($$(id))
            $$(id).close();

        webix.ui({
            view: "window",
            id,
            modal: true,
            position: "center",
            width: 560,
            height: 640,
            head: {
                view: "toolbar",
                elements: [
                    { view: "label", label: this.LABELS.helpTitle },
                    {
                        view: "icon",
                        icon: "wxi-close",
                        click: () => $$(id).close()
                    }
                ]
            },
            body: {
                view: "template",
                scroll: "y",
                css: "pg-help",
                template: this._helpHtml()
            }
        }).show();
    }

    _helpHtml() {
        const items = [
            {
                title: "ЕМЦ",
                when: "Начало чека (begin) — перед добавлением оплаты",
                text: "Признак того, что у товара нужно контролировать ЕМЦ. Если цена ниже — отказ «цена ниже минимальной розничной». По умолчанию включён у табака и никотиносодержащей продукции."
            },
            {
                title: "Контроль МРЦ",
                when: "Начало чека (begin) — перед добавлением оплаты",
                text: "Включён: цена должна точно совпасть с МРЦ. По умолчанию включён у табака."
            },
            {
                title: "Срок годности!",
                when: "Начало чека (begin) — перед добавлением оплаты",
                text: "Нет срока годности у марки — отказ «отсутствует срок годности». Чтобы исключить продажу товара при офлайн-проверке."
            },
            {
                title: "Есть срок годности",
                when: "Проверка марки (check) — при сканировании марки",
                text: "Продажу не запрещает. Для Фронтола 29 и выше — признак того, что у этого товара надо показать сообщение «проверь срок годности» при офлайн-проверке."
            },
            {
                title: "Запрет продажи по сроку",
                when: "Начало чека (begin) — перед добавлением оплаты",
                text: "Срок уже истёк — отказ продажи. Пустой срок этим флажком не проверяется."
            }
        ];

        return items.map(item =>
            `<div class="pg-help-item">` +
            `<div class="pg-help-title">${item.title}</div>` +
            `<div class="pg-help-when">${item.when}</div>` +
            `<div>${item.text}</div>` +
            `</div>`
        ).join("");
    }
}

export default new SettingsSchemaElementView();
