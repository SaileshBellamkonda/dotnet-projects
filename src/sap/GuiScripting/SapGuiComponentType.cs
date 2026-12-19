// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Classifies an SAP GUI scripting component.
/// </summary>
/// <remarks>
/// <para>
/// The values mirror SAP's <c>GuiComponentType</c>, without the <c>Gui</c> prefix. A type that a newer SAP GUI release adds and this enumeration does not name surfaces as
/// <see cref="Unknown"/> through <see cref="ISapGuiComponent.ComponentType"/>; <see cref="ISapGuiComponent.Type"/> still carries the class name.
/// </para>
/// </remarks>
public enum SapGuiComponentType
{
	/// <summary>A type that is not recognized.</summary>
	Unknown = -1,

	/// <summary>Base component.</summary>
	Component = 0,

	/// <summary>Visual component.</summary>
	VisualComponent = 1,

	/// <summary>Visual container.</summary>
	VisualContainer = 2,

	/// <summary>The application object.</summary>
	Application = 10,

	/// <summary>A connection to an SAP system.</summary>
	Connection = 11,

	/// <summary>A session.</summary>
	Session = 12,

	/// <summary>A frame window.</summary>
	FrameWindow = 20,

	/// <summary>The main window of a session.</summary>
	MainWindow = 21,

	/// <summary>A modal window (popup).</summary>
	ModalWindow = 22,

	/// <summary>A message window.</summary>
	MessageWindow = 23,

	/// <summary>A label.</summary>
	Label = 30,

	/// <summary>A text field.</summary>
	TextField = 31,

	/// <summary>A text field with a possible-entries help (<c>ctxt</c>).</summary>
	CTextField = 32,

	/// <summary>A password field.</summary>
	PasswordField = 33,

	/// <summary>A combo box.</summary>
	ComboBox = 34,

	/// <summary>The command field.</summary>
	OkCodeField = 35,

	/// <summary>A button.</summary>
	Button = 40,

	/// <summary>A radio button.</summary>
	RadioButton = 41,

	/// <summary>A check box.</summary>
	CheckBox = 42,

	/// <summary>A status pane.</summary>
	StatusPane = 43,

	/// <summary>A custom control container.</summary>
	CustomControl = 50,

	/// <summary>A container shell.</summary>
	ContainerShell = 51,

	/// <summary>A box.</summary>
	Box = 62,

	/// <summary>A container.</summary>
	Container = 70,

	/// <summary>A simple container.</summary>
	SimpleContainer = 71,

	/// <summary>A scroll container.</summary>
	ScrollContainer = 72,

	/// <summary>A list container.</summary>
	ListContainer = 73,

	/// <summary>The user area of a window.</summary>
	UserArea = 74,

	/// <summary>A splitter container.</summary>
	SplitterContainer = 75,

	/// <summary>A table control.</summary>
	TableControl = 80,

	/// <summary>A column of a table control.</summary>
	TableColumn = 81,

	/// <summary>A row of a table control.</summary>
	TableRow = 82,

	/// <summary>A tab strip.</summary>
	TabStrip = 90,

	/// <summary>A tab of a tab strip.</summary>
	Tab = 91,

	/// <summary>A scroll bar.</summary>
	Scrollbar = 100,

	/// <summary>A toolbar.</summary>
	Toolbar = 101,

	/// <summary>A title bar.</summary>
	Titlebar = 102,

	/// <summary>The status bar.</summary>
	Statusbar = 103,

	/// <summary>A menu.</summary>
	Menu = 110,

	/// <summary>A menu bar.</summary>
	Menubar = 111,

	/// <summary>A collection.</summary>
	Collection = 120,

	/// <summary>The session information object.</summary>
	SessionInfo = 121,

	/// <summary>A shell control such as a grid, tree, or toolbar; distinguished by its sub-type.</summary>
	Shell = 122,

	/// <summary>A GOS shell.</summary>
	GosShell = 123,

	/// <summary>A splitter shell.</summary>
	SplitterShell = 124,

	/// <summary>A dialog shell.</summary>
	DialogShell = 125,

	/// <summary>A dock shell.</summary>
	DockShell = 126,

	/// <summary>A context menu.</summary>
	ContextMenu = 127,

	/// <summary>A component collection.</summary>
	ComponentCollection = 128,

	/// <summary>A value-help view switch.</summary>
	ValueHelpViewSwitch = 129,

	/// <summary>A link in the status bar.</summary>
	StatusBarLink = 130,
}
