// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

public sealed partial class SapGuiMockScreen
{
	// The character column of a field that has a label in front of it.
	private const int FIELD_COLUMN = 20;

	private int _row;

	/// <summary>Adds a text field.</summary>
	/// <param name="id">The component ID, for example <c>usr/txtVBAK-VBELN</c>.</param>
	/// <param name="text">The initial content.</param>
	/// <param name="label">The label in front of the field, which <see cref="ISapGuiSession.FindByLabel{T}"/> finds it by.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement TextField(string id, string text = "", string? label = null) => AddLabelled(id, SapGuiComponentType.TextField, text, label);

	/// <summary>Adds a password field. Its content does not appear in the text of recorded actions.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="label">The label in front of the field.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement PasswordField(string id, string? label = null) => AddLabelled(id, SapGuiComponentType.PasswordField, string.Empty, label);

	/// <summary>Adds a check box.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="text">The label of the check box.</param>
	/// <param name="isSelected">Whether it is checked.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement CheckBox(string id, string text = "", bool isSelected = false) => AddToggle(id, SapGuiComponentType.CheckBox, text, isSelected);

	/// <summary>Adds a radio button. Selecting it clears the other radio buttons of its container.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="text">The label of the radio button.</param>
	/// <param name="isSelected">Whether it is selected.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement RadioButton(string id, string text = "", bool isSelected = false) => AddToggle(id, SapGuiComponentType.RadioButton, text, isSelected);

	/// <summary>Adds a button.</summary>
	/// <param name="id">The component ID, for example <c>tbar[1]/btn[8]</c>.</param>
	/// <param name="text">The button text.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement Button(string id, string text = "") => Add(id, SapGuiComponentType.Button, text);

	/// <summary>Adds a label.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="text">The text.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement Label(string id, string text) => Add(id, SapGuiComponentType.Label, text);

	/// <summary>Adds a tab; the tab strip is the container that the ID names.</summary>
	/// <param name="id">The component ID, for example <c>usr/tabsMAIN/tabpDETAILS</c>.</param>
	/// <param name="title">The tab title.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement Tab(string id, string title) => Add(id, SapGuiComponentType.Tab, title);

	/// <summary>Adds a menu entry.</summary>
	/// <param name="id">The component ID, for example <c>mbar/menu[0]/menu[1]</c>.</param>
	/// <param name="text">The menu text.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement Menu(string id, string text) => Add(id, SapGuiComponentType.Menu, text);

	/// <summary>Adds a combo box.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="label">The label in front of the box.</param>
	/// <returns>The control; add its entries with <see cref="SapGuiMockComboBox.AddEntry"/>.</returns>
	public SapGuiMockComboBox ComboBox(string id, string? label = null)
	{
		SapGuiMockComboBox comboBox = Register(new SapGuiMockComboBox(Prepare(id)));
		PlaceWithLabel(comboBox, label);
		return comboBox;
	}

	/// <summary>Adds an ALV grid.</summary>
	/// <param name="id">The component ID, for example <c>usr/cntlGRID1/shellcont/shell</c>.</param>
	/// <param name="columns">The technical column names.</param>
	/// <returns>The control; add its rows with <see cref="SapGuiMockGrid.AddRow"/>.</returns>
	public SapGuiMockGrid Grid(string id, params string[] columns)
	{
		ArgumentNullException.ThrowIfNull(columns);
		return Register(new SapGuiMockGrid(Prepare(id), columns));
	}

	/// <summary>Adds a table control.</summary>
	/// <param name="id">The component ID, for example <c>usr/tblSAPLMOCKTC</c>.</param>
	/// <param name="columnTitles">The column titles.</param>
	/// <returns>The control; add its rows with <see cref="SapGuiMockTable.AddRow"/>.</returns>
	public SapGuiMockTable Table(string id, params string[] columnTitles)
	{
		ArgumentNullException.ThrowIfNull(columnTitles);
		return Register(new SapGuiMockTable(Prepare(id), columnTitles));
	}

	/// <summary>Adds a tree.</summary>
	/// <param name="id">The component ID.</param>
	/// <returns>The control; add its nodes with <see cref="SapGuiMockTree.AddNode"/>.</returns>
	public SapGuiMockTree Tree(string id) => Register(new SapGuiMockTree(Prepare(id)));

	/// <summary>Adds a text editor.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="text">The content; lines are separated by line feeds.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement TextEditor(string id, string text = "")
	{
		ArgumentNullException.ThrowIfNull(text);
		SapGuiMockElement editor = Register(new MockTextEditor(Prepare(id)));
		editor.Text = text;
		return editor;
	}

	/// <summary>Adds a toolbar control.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="buttonIds">The IDs of its buttons.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement Toolbar(string id, params string[] buttonIds)
	{
		ArgumentNullException.ThrowIfNull(buttonIds);
		return Register(new MockToolbar(Prepare(id), buttonIds));
	}

	/// <summary>Adds a component of any type.</summary>
	/// <param name="id">The component ID.</param>
	/// <param name="type">The component type.</param>
	/// <param name="text">The text.</param>
	/// <returns>The control.</returns>
	public SapGuiMockElement Add(string id, SapGuiComponentType type, string text = "")
	{
		ArgumentNullException.ThrowIfNull(text);
		SapGuiMockElement element = Register(new SapGuiMockElement(Prepare(id), type));
		element.Text = text;
		element.Row = ++_row;
		return element;
	}

	// Puts a control that was built elsewhere on the screen, such as the hit list of a value help.
	internal void Attach(SapGuiMockElement element)
	{
		Prepare(element.Id);
		Register(element);
	}

	private SapGuiMockElement AddLabelled(string id, SapGuiComponentType type, string text, string? label)
	{
		ArgumentNullException.ThrowIfNull(text);
		SapGuiMockElement element = Register(new SapGuiMockElement(Prepare(id), type));
		element.Text = text;
		PlaceWithLabel(element, label);
		return element;
	}

	private SapGuiMockElement AddToggle(string id, SapGuiComponentType type, string text, bool isSelected)
	{
		SapGuiMockElement element = Add(id, type, text);
		element.IsSelected = isSelected;
		return element;
	}

	private void PlaceWithLabel(SapGuiMockElement element, string? label)
	{
		element.Row = ++_row;
		if (label is null)
		{
			return;
		}

		element.Column = FIELD_COLUMN;
		string parent = MockIds.Parent(element.Id);
		SapGuiMockElement caption = Register(new SapGuiMockElement($"{parent}/lbl{element.Name}", SapGuiComponentType.Label));
		caption.Text = label;
		caption.Row = element.Row;
	}

	// Creates the containers that an ID names, and returns the ID relative to the window.
	private string Prepare(string id)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		string path = MockIds.Relative(id);
		string parent = MockIds.Parent(path);
		if (parent.Length > 0)
		{
			Container(parent);
		}

		return path;
	}

	private void Container(string path)
	{
		if (!_elements.ContainsKey(path))
		{
			Register(new SapGuiMockElement(Prepare(path), MockIds.ContainerType(path)));
		}
	}

	private T Register<T>(T element)
		where T : SapGuiMockElement
	{
		if (_elements.TryGetValue(element.Id, out SapGuiMockElement? existing))
		{
			_order[_order.IndexOf(existing)] = element;
		}
		else
		{
			_order.Add(element);
		}

		_elements[element.Id] = element;
		return element;
	}
}
