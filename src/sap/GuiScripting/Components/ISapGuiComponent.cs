// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A component on an SAP GUI screen, and the base of every typed component interface.
/// </summary>
/// <remarks>
/// <para>
/// Components are not disposable: the owning <see cref="ISapGuiSession"/> tracks them and releases them. A reference goes stale after a server round-trip, so look the
/// component up again after navigating. <see cref="ISapGuiSession.FindById(string)"/> returns the most specific typed interface for the component; a type without a wrapper
/// is returned as this interface.
/// </para>
/// </remarks>
public interface ISapGuiComponent
{
	/// <summary>
	/// Gets the full ID of the component.
	/// </summary>
	/// <value>The ID, for example <c>/app/con[0]/ses[0]/wnd[0]/usr/txtRSYST-BNAME</c>.</value>
	string Id { get; }

	/// <summary>
	/// Gets the name of the component.
	/// </summary>
	/// <value>The technical name, for example <c>RSYST-BNAME</c>.</value>
	string Name { get; }

	/// <summary>
	/// Gets the class name of the component.
	/// </summary>
	/// <value>The SAP GUI class name, for example <c>GuiTextField</c>.</value>
	string Type { get; }

	/// <summary>
	/// Gets the classification of the component.
	/// </summary>
	/// <value>The component type, or <see cref="SapGuiComponentType.Unknown"/> when it is not recognized.</value>
	SapGuiComponentType ComponentType { get; }

	/// <summary>
	/// Gets or sets the text of the component.
	/// </summary>
	/// <value>The displayed or entered text. Labels are read-only and password fields cannot be read.</value>
	string Text { get; set; }

	/// <summary>
	/// Gets a value indicating whether the user can change the component.
	/// </summary>
	/// <value><see langword="true"/> when the component accepts input; otherwise, <see langword="false"/>.</value>
	bool IsChangeable { get; }

	/// <summary>
	/// Moves the input focus to the component.
	/// </summary>
	void SetFocus();

	/// <summary>
	/// Turns the visual highlight of the component on or off.
	/// </summary>
	/// <param name="enabled"><see langword="true"/> to draw the highlight; <see langword="false"/> to remove it.</param>
	void Highlight(bool enabled);

	/// <summary>
	/// Opens the context menu of the component, as a right click does.
	/// </summary>
	/// <returns>The menu. It has no entries when SAP offers none for the component.</returns>
	/// <remarks>
	/// <para>
	/// A component without a context menu, such as a toolbar button, raises a <see cref="SapGuiException"/>. For a cell of a grid or a node of a tree, use the methods of
	/// <see cref="ISapGuiGridView"/> and <see cref="ISapGuiTree"/>.
	/// </para>
	/// </remarks>
	ISapGuiContextMenu ShowContextMenu();
}
