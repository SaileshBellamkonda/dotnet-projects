// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The names of the SAP GUI scripting COM members that the library calls late-bound, kept in one place.
/// </summary>
/// <remarks>
/// <para>
/// Late binding has no compile-time check, so every member name the library uses is listed here and exercised by the integration suite. The names follow the SAP GUI
/// scripting API documentation and were confirmed against the 8.00 and 8.10 type libraries, except the members that open and close connections and sessions by
/// connection string or ID and minimize windows, which were confirmed against a 7.40 client.
/// </para>
/// </remarks>
internal static class SapGuiMembers
{
	// Root object in the running object table
	internal const string GET_SCRIPTING_ENGINE = "GetScriptingEngine";

	// GuiComponent, GuiVComponent, GuiContainer
	internal const string ID = "Id";
	internal const string NAME = "Name";
	internal const string TYPE = "Type";
	internal const string TYPE_AS_NUMBER = "TypeAsNumber";
	internal const string TEXT = "Text";
	internal const string TOOLTIP = "Tooltip";
	internal const string CHANGEABLE = "Changeable";
	internal const string SET_FOCUS = "SetFocus";
	internal const string VISUALIZE = "Visualize";
	internal const string SUB_TYPE = "SubType";
	internal const string PARENT = "Parent";
	internal const string CHILDREN = "Children";
	internal const string FIND_BY_ID = "FindById";

	// GuiComponentCollection
	internal const string COUNT = "Count";
	internal const string LENGTH = "Length";
	internal const string ELEMENT_AT = "ElementAt";

	// GuiApplication
	internal const string MAJOR_VERSION = "MajorVersion";
	internal const string ACTIVE_SESSION = "ActiveSession";
	internal const string OPEN_CONNECTION = "OpenConnection";
	internal const string OPEN_CONNECTION_BY_STRING = "OpenConnectionByConnectionString";
	internal const string CONNECTION_ERROR_TEXT = "ConnectionErrorText";

	// GuiConnection
	internal const string DESCRIPTION = "Description";
	internal const string DISABLED_BY_SERVER = "DisabledByServer";
	internal const string CLOSE_CONNECTION = "CloseConnection";
	internal const string CLOSE_SESSION = "CloseSession";

	// GuiSession
	internal const string INFO = "Info";
	internal const string BUSY = "Busy";
	internal const string ACTIVE_WINDOW = "ActiveWindow";
	internal const string START_TRANSACTION = "StartTransaction";
	internal const string END_TRANSACTION = "EndTransaction";
	internal const string SEND_COMMAND = "SendCommand";
	internal const string CREATE_SESSION = "CreateSession";
	internal const string GET_OBJECT_TREE = "GetObjectTree";

	// GuiSessionInfo
	internal const string SYSTEM_NAME = "SystemName";
	internal const string CLIENT = "Client";
	internal const string USER = "User";
	internal const string LANGUAGE = "Language";
	internal const string TRANSACTION = "Transaction";
	internal const string PROGRAM = "Program";
	internal const string SCREEN_NUMBER = "ScreenNumber";
	internal const string SESSION_NUMBER = "SessionNumber";

	// GuiFrameWindow, GuiModalWindow
	internal const string SEND_V_KEY = "SendVKey";
	internal const string IS_V_KEY_ALLOWED = "IsVKeyAllowed";
	internal const string MAXIMIZE = "Maximize";
	internal const string ICONIFY = "Iconify";
	internal const string RESTORE = "Restore";
	internal const string ICONIC = "Iconic";
	internal const string CLOSE = "Close";
	internal const string HARD_COPY_TO_MEMORY = "HardCopyToMemory";
	internal const string POPUP_DIALOG_TEXT = "PopupDialogText";

	// GuiStatusbar
	internal const string MESSAGE_TYPE = "MessageType";
	internal const string MESSAGE_ID = "MessageId";
	internal const string MESSAGE_NUMBER = "MessageNumber";
	internal const string MESSAGE_PARAMETER = "MessageParameter";
	internal const string MESSAGE_AS_POPUP = "MessageAsPopup";

	// GuiVComponent position in characters, and GuiComponent container flag
	internal const string CHAR_TOP = "CharTop";
	internal const string CHAR_LEFT = "CharLeft";
	internal const string CONTAINER_TYPE = "ContainerType";

	// GuiTextField family
	internal const string DISPLAYED_TEXT = "DisplayedText";
	internal const string MAX_LENGTH = "MaxLength";
	internal const string REQUIRED = "Required";
	internal const string NUMERICAL = "Numerical";
	internal const string CARET_POSITION = "CaretPosition";

	// GuiButton, GuiTab, GuiMenu, GuiRadioButton, GuiCheckBox, GuiComboBox
	internal const string PRESS = "Press";
	internal const string SELECT = "Select";
	internal const string SELECTED = "Selected";
	internal const string KEY = "Key";
	internal const string VALUE = "Value";
	internal const string ENTRIES = "Entries";

	// GuiGridView
	internal const string ROW_COUNT = "RowCount";
	internal const string VISIBLE_ROW_COUNT = "VisibleRowCount";
	internal const string FIRST_VISIBLE_ROW = "FirstVisibleRow";
	internal const string COLUMN_ORDER = "ColumnOrder";
	internal const string GET_DISPLAYED_COLUMN_TITLE = "GetDisplayedColumnTitle";
	internal const string GET_CELL_VALUE = "GetCellValue";
	internal const string SELECTED_ROWS = "SelectedRows";
	internal const string SET_CURRENT_CELL = "SetCurrentCell";
	internal const string CLICK = "Click";
	internal const string DOUBLE_CLICK = "DoubleClick";
	internal const string MODIFY_CELL = "ModifyCell";
	internal const string TRIGGER_MODIFIED = "TriggerModified";
	internal const string PRESS_TOOLBAR_BUTTON = "PressToolbarButton";
	internal const string SELECT_CONTEXT_MENU_ITEM = "SelectContextMenuItem";
	internal const string SELECT_CONTEXT_MENU_ITEM_BY_TEXT = "SelectContextMenuItemByText";
	internal const string SHOW_CONTEXT_MENU = "ShowContextMenu";
	internal const string CONTEXT_MENU = "ContextMenu";
	internal const string DEFAULT_CONTEXT_MENU = "DefaultContextMenu";
	internal const string NODE_CONTEXT_MENU = "NodeContextMenu";
	internal const string ITEM_CONTEXT_MENU = "ItemContextMenu";
	internal const string CURRENT_CONTEXT_MENU = "CurrentContextMenu";
	internal const string GET_CELL_CHANGEABLE = "GetCellChangeable";
	internal const string GET_CELL_CHECK_BOX_CHECKED = "GetCellCheckBoxChecked";
	internal const string MODIFY_CHECK_BOX = "ModifyCheckBox";
	internal const string SELECT_ALL = "SelectAll";

	// GuiTableControl
	internal const string COLUMNS = "Columns";
	internal const string TITLE = "Title";
	internal const string GET_CELL = "GetCell";
	internal const string GET_ABSOLUTE_ROW = "GetAbsoluteRow";
	internal const string VERTICAL_SCROLLBAR = "VerticalScrollbar";
	internal const string POSITION = "Position";
	internal const string MAXIMUM = "Maximum";

	// GuiTree
	internal const string SELECTED_NODE = "SelectedNode";
	internal const string GET_ALL_NODE_KEYS = "GetAllNodeKeys";
	internal const string GET_NODE_TEXT_BY_KEY = "GetNodeTextByKey";
	internal const string GET_ITEM_TEXT = "GetItemText";
	internal const string FIND_NODE_KEY_BY_PATH = "FindNodeKeyByPath";
	internal const string EXPAND_NODE = "ExpandNode";
	internal const string COLLAPSE_NODE = "CollapseNode";
	internal const string SELECT_NODE = "SelectNode";
	internal const string DOUBLE_CLICK_NODE = "DoubleClickNode";
	internal const string GET_COLUMN_NAMES = "GetColumnNames";
	internal const string SELECT_ITEM = "SelectItem";
	internal const string DOUBLE_CLICK_ITEM = "DoubleClickItem";
	internal const string CLICK_LINK = "ClickLink";
	internal const string GET_CHECK_BOX_STATE = "GetCheckBoxState";
	internal const string CHANGE_CHECK_BOX = "ChangeCheckbox";

	// GuiTextedit
	internal const string LINE_COUNT = "LineCount";
	internal const string GET_LINE_TEXT = "GetLineText";
	internal const string SET_SELECTION_INDEXES = "SetSelectionIndexes";

	// GuiTabStrip
	internal const string SELECTED_TAB = "SelectedTab";

	// GuiToolbarControl
	internal const string BUTTON_COUNT = "ButtonCount";
	internal const string GET_BUTTON_ID = "GetButtonId";
	internal const string PRESS_BUTTON = "PressButton";
	internal const string SELECT_MENU_ITEM = "SelectMenuItem";
}
