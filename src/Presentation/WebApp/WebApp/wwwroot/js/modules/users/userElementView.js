import { Text, PasswordBox } from '../../utils/ui.js';
import { newUuid } from '../../utils/uuid.js';
import usersService from '../../services/usersService.js';
import organizationService from '../../services/organizationService.js';
import instanceGroupService from '../../services/instanceGroupService.js';
import { ROLE_OPTIONS, ROLES } from '../../config/roleAccess.js';
import { visibilityHint, visibilityTabs } from './userVisibility.js';

class UserElementView {
    constructor() {
        this.elementId = "";
        this._stylesAdded = false;
        this._hotkeys = null;

        this.LABELS = {
            name: "Имя",
            role: "Роль",
            password: "Пароль",
            changePassword: "Сменить пароль",
            newPassword: "Новый пароль",
            confirmPassword: "Повторите пароль",
            passwordsMismatch: "Пароли не совпадают",
            passwordChanged: "Пароль изменён",
            invalidNameMessage: "укажите имя",
            invalidPasswordMessage: "укажите пароль",
            formTitle: "Пользователь",
            organizations: "Видимость организаций",
            groups: "Видимость групп инстансов",
            allOrganizationsVisible: "Видны все организации",
            allGroupsVisible: "Видны все группы инстансов",
            column: "Название",
            pickOrganization: "Выберите организацию",
            pickGroup: "Выберите группу инстансов",
            add: "Добавить",
            remove: "Удалить",
            nothingToAdd: "Больше нечего добавить",
            createButton: "Сохранить",
            cancelButton: "Отмена"
        };

        this.NAMES = {
            windowId: "userElementWindow",
            formId: "userElementForm",
            name: "userName",
            role: "userRole",
            password: "userPassword",
            organizations: "userOrganizations",
            groups: "userGroups",
            organizationsHint: "userOrganizationsHint",
            groupsHint: "userGroupsHint",
            visibilityTabs: "userVisibilityTabs",
            visibilityPanels: "userVisibilityPanels",
            pickWindow: "userVisibilityPick",
            pickSelect: "userVisibilityPickSelect",
            pickAddButton: "userVisibilityPickAdd",
            pickCancelButton: "userVisibilityPickCancel",
            saveButton: "userSaveButton",
            cancelButton: "userCancelButton",
            changePasswordBtn: "userChangePasswordBtn",
            passwordWindowId: "userPasswordWindow",
            passwordFormId: "userPasswordForm",
            passwordSaveButton: "userPasswordSaveButton",
            passwordCancelButton: "userPasswordCancelButton",
            newPassword: "userNewPassword",
            confirmPassword: "userConfirmPassword"
        };
    }

    showDialog(editedData = {}, onSuccess, onClose) {
        const isNew = !editedData.id;
        this.elementId = editedData.id || newUuid();

        if ($$(this.NAMES.windowId)) {
            $$(this.NAMES.windowId).destructor();
        }

        const elements = [
            Text(
                this.LABELS.name,
                this.NAMES.name,
                editedData.name || "",
                { required: true, invalidMessage: this.LABELS.invalidNameMessage }
            ),
            {
                view: "richselect",
                label: this.LABELS.role,
                labelPosition: "top",
                id: this.NAMES.role,
                name: this.NAMES.role,
                options: ROLE_OPTIONS,
                value: editedData.role || (isNew ? ROLES.USER : ROLES.ADMINISTRATOR)
            }
        ];

        if (isNew) {
            elements.push(PasswordBox(
                this.LABELS.password,
                this.NAMES.password,
                { required: true, invalidMessage: this.LABELS.invalidPasswordMessage }
            ));
        } else {
            elements.push({
                view: "button",
                id: this.NAMES.changePasswordBtn,
                value: this.LABELS.changePassword,
                click: () => this._showChangePasswordDialog()
            });
        }

        const visibility = visibilityTabs(this, editedData);
        elements.push(visibility.body);

        elements.push(this._createButtons(isNew, onSuccess));

        this._addStyles();

        webix.ui({
            view: "window",
            id: this.NAMES.windowId,
            modal: true,
            width: Math.min(window.innerWidth - 40, 780),
            position: "center",
            on: {
                onDestruct: () => {
                    this._clearHotkeys();
                    if (onClose) {
                        onClose();
                    }
                }
            },
            head: this.LABELS.formTitle,
            body: {
                view: "form",
                id: this.NAMES.formId,
                elements
            }
        }).show();

        this._setHotkeys(this._userHotkeys());
        this._selectVisibilityTab(visibility.tabs[0].id);

        this._organizations = [];
        this._groups = [];
        this._loadDirectories();

        setTimeout(() => {
            const nameField = $$(this.NAMES.name);
            if (nameField) {
                nameField.focus();
            }
        }, 100);
    }

    _createButtons(isNew, onSuccess) {
        return {
            cols: [
                {},
                {
                    view: "button",
                    id: this.NAMES.saveButton,
                    value: this.LABELS.createButton,
                    click: () => this._send(isNew, onSuccess)
                },
                {
                    view: "button",
                    id: this.NAMES.cancelButton,
                    value: this.LABELS.cancelButton,
                    click: () => $$(this.NAMES.windowId).close()
                }
            ]
        };
    }

    _userHotkeys() {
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

    _passwordHotkeys() {
        return [
            {
                key: "esc",
                handler: () => this._clickHotkeyButton(this.NAMES.passwordCancelButton, this.NAMES.passwordWindowId)
            },
            {
                key: "alt+enter",
                handler: () => this._clickHotkeyButton(this.NAMES.passwordSaveButton, this.NAMES.passwordWindowId)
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

    _restoreUserHotkeys() {
        if ($$(this.NAMES.windowId))
            this._setHotkeys(this._userHotkeys());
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

    async _send(isNew, onSuccess) {
        const form = $$(this.NAMES.formId);
        if (!this._validate(isNew)) {
            return;
        }

        webix.extend(form, webix.ProgressBar);
        form.showProgress({ type: "icon" });
        form.disable();

        const data = {
            id: this.elementId,
            name: $$(this.NAMES.name).getValue(),
            role: $$(this.NAMES.role).getValue(),
            password: isNew ? $$(this.NAMES.password).getValue() : "",
            organizationIds: this._ids(this.NAMES.organizations),
            instanceGroupIds: this._ids(this.NAMES.groups)
        };

        try {
            if (isNew) {
                await usersService.create(data);
            } else {
                await usersService.update(data);
            }

            if (onSuccess) {
                onSuccess({
                    id: data.id,
                    name: data.name
                });
            }

            $$(this.NAMES.windowId).close();
        } catch (error) {
            webix.message({ text: error.message, type: "error" });
            form.enable();
            form.hideProgress();
        }
    }

    _showChangePasswordDialog() {
        if ($$(this.NAMES.passwordWindowId)) {
            $$(this.NAMES.passwordWindowId).close();
        }

        this._setHotkeys(this._passwordHotkeys());

        webix.ui({
            view: "window",
            id: this.NAMES.passwordWindowId,
            modal: true,
            width: 400,
            position: "center",
            head: this.LABELS.changePassword,
            on: {
                onDestruct: () => this._restoreUserHotkeys()
            },
            body: {
                view: "form",
                id: this.NAMES.passwordFormId,
                elements: [
                    PasswordBox(this.LABELS.newPassword, this.NAMES.newPassword, { required: true }),
                    PasswordBox(this.LABELS.confirmPassword, this.NAMES.confirmPassword, { required: true }),
                    {
                        cols: [
                            {},
                            {
                                view: "button",
                                id: this.NAMES.passwordSaveButton,
                                value: this.LABELS.createButton,
                                click: () => this._sendPassword()
                            },
                            {
                                view: "button",
                                id: this.NAMES.passwordCancelButton,
                                value: this.LABELS.cancelButton,
                                click: () => $$(this.NAMES.passwordWindowId).close()
                            }
                        ]
                    }
                ]
            }
        }).show();
    }

    async _sendPassword() {
        const form = $$(this.NAMES.passwordFormId);
        const password = ($$(this.NAMES.newPassword).getValue() || "").trim();
        const confirm = ($$(this.NAMES.confirmPassword).getValue() || "").trim();

        if (!password) {
            webix.message({ text: this.LABELS.invalidPasswordMessage, type: "error" });
            return;
        }

        if (password !== confirm) {
            webix.message({ text: this.LABELS.passwordsMismatch, type: "error" });
            return;
        }

        webix.extend(form, webix.ProgressBar);
        form.showProgress({ type: "icon" });
        form.disable();

        try {
            await usersService.changePassword(this.elementId, password);
            webix.message({ text: this.LABELS.passwordChanged, type: "success" });
            $$(this.NAMES.passwordWindowId).close();
        } catch (error) {
            webix.message({ text: error.message, type: "error" });
            form.enable();
            form.hideProgress();
        }
    }

    _validate(isNew) {
        const name = $$(this.NAMES.name).getValue();
        if (!name) {
            webix.message({ text: this.LABELS.invalidNameMessage, type: "error" });
            return false;
        }

        if (isNew) {
            const password = $$(this.NAMES.password).getValue();
            if (!password) {
                webix.message({ text: this.LABELS.invalidPasswordMessage, type: "error" });
                return false;
            }
        }

        return true;
    }

    showVisibilityTab(tabId) {
        const panels = $$(this.NAMES.visibilityPanels);
        if (panels)
            panels.setValue(tabId);
    }

    _selectVisibilityTab(tabId) {
        const sidebar = $$(this.NAMES.visibilityTabs);
        if (sidebar)
            sidebar.select(tabId);
    }

    addVisibilityRow(tab) {
        this._addRow(
            tab.tableId,
            tab.directory(),
            tab.pickTitle,
            () => this._syncVisibilityHint(tab)
        );
    }

    removeVisibilityRow(tab) {
        if (this._removeRow(tab.tableId))
            this._syncVisibilityHint(tab);
    }

    _syncVisibilityHint(tab) {
        const table = $$(tab.tableId);
        const hint = $$(tab.hintId);
        if (!table || !hint)
            return;

        hint.define("template", visibilityHint(tab, table.count()));
        hint.refresh();
    }

    _addStyles() {
        if (this._stylesAdded)
            return;

        this._stylesAdded = true;
        webix.html.addStyle(
            ".user-visibility-hint .webix_template{padding:4px 0 0 0;font-size:12px;color:#94a1b3;}",
            "user-visibility-hint-styles"
        );
    }

    async _loadDirectories() {
        try {
            const [organizations, groups] = await Promise.all([
                this._allOrganizations(),
                instanceGroupService.allLinks()
            ]);
            this._organizations = organizations;
            this._groups = groups || [];
            this._applyNames(this.NAMES.organizations, this._organizations);
            this._applyNames(this.NAMES.groups, this._groups);
        } catch (error) {
            webix.message({ text: error.message, type: "error" });
        }
    }

    _applyNames(tableId, directory) {
        const table = $$(tableId);
        if (!table)
            return;

        table.data.each((row) => {
            const found = directory.find((item) => item.id === row.id);
            if (found && found.name)
                table.updateItem(row.id, { name: found.name });
        });
    }

    async _allOrganizations() {
        const pageSize = 200;
        let page = 1;
        let rows = [];
        while (page < 50) {
            const result = await organizationService.list(page, pageSize);
            const content = result.content || [];
            rows = rows.concat(content);
            if (content.length < pageSize || rows.length >= (result.totalCount || rows.length))
                break;
            page += 1;
        }
        return rows;
    }

    _addRow(tableId, directory, title, onAdded) {
        const table = $$(tableId);
        if (!table)
            return;

        const taken = new Set(table.serialize().map((row) => row.id));
        const options = (directory || [])
            .filter((item) => item && item.id && !taken.has(item.id))
            .map((item) => ({ id: item.id, value: item.name || item.id }));
        if (options.length === 0) {
            webix.message(this.LABELS.nothingToAdd);
            return;
        }

        this._pick(title, options, (id) => {
            const item = directory.find((row) => row.id === id);
            table.add({ id, name: item?.name || id });
            if (onAdded)
                onAdded();
        });
    }

    _removeRow(tableId) {
        const table = $$(tableId);
        if (!table)
            return false;

        const selected = table.getSelectedId();
        if (!selected)
            return false;

        table.remove(selected);
        return true;
    }

    _pick(title, options, onAdd) {
        if ($$(this.NAMES.pickWindow))
            $$(this.NAMES.pickWindow).destructor();

        this._setHotkeys(this._pickHotkeys());

        webix.ui({
            view: "window",
            id: this.NAMES.pickWindow,
            modal: true,
            width: 420,
            position: "center",
            head: title,
            on: {
                onDestruct: () => this._restoreUserHotkeys()
            },
            body: {
                rows: [
                    {
                        view: "richselect",
                        id: this.NAMES.pickSelect,
                        label: title,
                        labelPosition: "top",
                        options,
                        value: options[0].id
                    },
                    {
                        cols: [
                            {},
                            {
                                view: "button",
                                id: this.NAMES.pickAddButton,
                                value: this.LABELS.add,
                                width: 140,
                                click: () => {
                                    const id = $$(this.NAMES.pickSelect).getValue();
                                    if (id)
                                        onAdd(id);
                                    $$(this.NAMES.pickWindow).close();
                                }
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
    }

    _ids(tableId) {
        const table = $$(tableId);
        if (!table)
            return [];

        return table.serialize().map((row) => row.id).filter(Boolean);
    }
}

export default new UserElementView();
