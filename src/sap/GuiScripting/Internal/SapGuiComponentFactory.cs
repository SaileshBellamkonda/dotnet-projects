// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Maps a COM component to the typed wrapper that represents it.
/// </summary>
/// <remarks>
/// <para>
/// This is the single mapping point. The wrapper follows <c>TypeAsNumber</c>; shells (type 122) are told apart by <c>SubType</c>. An unknown type falls back to the plain
/// <see cref="ISapGuiComponent"/> wrapper. No <see langword="dynamic"/> is used.
/// </para>
/// </remarks>
internal static class SapGuiComponentFactory
{
	private const string GRID_SUB_TYPE = "GridView";
	private const string TREE_SUB_TYPE = "Tree";
	private const string TOOLBAR_SUB_TYPE = "Toolbar";
	private const string TEXT_EDIT_SUB_TYPE = "TextEdit";

	/// <summary>
	/// Reads the component type of a COM object.
	/// </summary>
	/// <param name="dispatcher">The dispatcher.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <returns>The component type, or <see cref="SapGuiComponentType.Unknown"/> for a number that the library does not define.</returns>
	internal static SapGuiComponentType ReadType(IComDispatcher dispatcher, object comObject)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(comObject);

		SapGuiComponentType type = (SapGuiComponentType)dispatcher.GetInt32(comObject, SapGuiMembers.TYPE_AS_NUMBER);
		return Enum.IsDefined(type) ? type : SapGuiComponentType.Unknown;
	}

	/// <summary>
	/// Creates the wrapper for a component COM object.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <returns>The wrapper.</returns>
	internal static SapGuiComponent Create(SapGuiSession session, object comObject)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(comObject);

		SapGuiComponentType type = ReadType(session.Context.Dispatcher, comObject);
		return type switch
		{
			SapGuiComponentType.FrameWindow or SapGuiComponentType.MainWindow => new SapGuiWindow(session, comObject, type),
			SapGuiComponentType.ModalWindow or SapGuiComponentType.MessageWindow => new SapGuiPopup(session, comObject, type),
			SapGuiComponentType.Label => new SapGuiLabel(session, comObject, type),
			SapGuiComponentType.TextField or SapGuiComponentType.CTextField or SapGuiComponentType.PasswordField or SapGuiComponentType.OkCodeField => new SapGuiTextField(session, comObject, type),
			SapGuiComponentType.ComboBox => new SapGuiComboBox(session, comObject, type),
			SapGuiComponentType.Button => new SapGuiButton(session, comObject, type),
			SapGuiComponentType.RadioButton => new SapGuiRadioButton(session, comObject, type),
			SapGuiComponentType.CheckBox => new SapGuiCheckBox(session, comObject, type),
			SapGuiComponentType.TableControl => new SapGuiTableControl(session, comObject, type),
			SapGuiComponentType.TabStrip => new SapGuiTabStrip(session, comObject, type),
			SapGuiComponentType.Tab => new SapGuiTab(session, comObject, type),
			SapGuiComponentType.Menu => new SapGuiMenu(session, comObject, type),
			SapGuiComponentType.Shell => CreateShell(session, comObject, type),
			_ => new SapGuiComponent(session, comObject, type),
		};
	}

	/// <summary>
	/// Gets the component types that a label lookup returns for a typed interface.
	/// </summary>
	/// <param name="componentInterface">The interface that the caller asked for.</param>
	/// <returns>The component types; empty for an interface that has no label-addressed input.</returns>
	internal static IReadOnlyList<SapGuiComponentType> GetLabelLookupTypes(Type componentInterface)
	{
		ArgumentNullException.ThrowIfNull(componentInterface);

		SapGuiComponentType[] textFields = [SapGuiComponentType.TextField, SapGuiComponentType.CTextField, SapGuiComponentType.PasswordField];
		if (componentInterface == typeof(ISapGuiTextField))
		{
			return textFields;
		}

		if (componentInterface == typeof(ISapGuiComponent))
		{
			return [.. textFields, SapGuiComponentType.ComboBox, SapGuiComponentType.CheckBox, SapGuiComponentType.RadioButton];
		}

		if (componentInterface == typeof(ISapGuiComboBox))
		{
			return [SapGuiComponentType.ComboBox];
		}

		if (componentInterface == typeof(ISapGuiCheckBox))
		{
			return [SapGuiComponentType.CheckBox];
		}

		if (componentInterface == typeof(ISapGuiRadioButton))
		{
			return [SapGuiComponentType.RadioButton];
		}

		return [];
	}

	private static SapGuiComponent CreateShell(SapGuiSession session, object comObject, SapGuiComponentType type)
	{
		string subType;
		try
		{
			subType = session.Context.Dispatcher.GetString(comObject, SapGuiMembers.SUB_TYPE);
		}
		catch (SapGuiException)
		{
			subType = string.Empty;
		}

		return subType switch
		{
			_ when string.Equals(subType, GRID_SUB_TYPE, StringComparison.OrdinalIgnoreCase) => new SapGuiGridView(session, comObject, type),
			_ when string.Equals(subType, TREE_SUB_TYPE, StringComparison.OrdinalIgnoreCase) => new SapGuiTree(session, comObject, type),
			_ when string.Equals(subType, TOOLBAR_SUB_TYPE, StringComparison.OrdinalIgnoreCase) => new SapGuiToolbarControl(session, comObject, type),
			_ when string.Equals(subType, TEXT_EDIT_SUB_TYPE, StringComparison.OrdinalIgnoreCase) => new SapGuiTextEdit(session, comObject, type),
			_ => new SapGuiComponent(session, comObject, type),
		};
	}
}
