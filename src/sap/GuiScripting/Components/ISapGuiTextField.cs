// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// An input field: a text field, a field with a possible-entries help, a password field, or the command field.
/// </summary>
/// <remarks>
/// <para>
/// The value is read and written through <see cref="ISapGuiComponent.Text"/>. The text of a password field cannot be read back.
/// </para>
/// </remarks>
public interface ISapGuiTextField : ISapGuiComponent
{
	/// <summary>
	/// Gets the text as the field displays it.
	/// </summary>
	/// <value>The displayed text, which can differ from <see cref="ISapGuiComponent.Text"/> through formatting or truncation.</value>
	string DisplayedText { get; }

	/// <summary>
	/// Gets the maximum number of characters that the field accepts.
	/// </summary>
	/// <value>The maximum length.</value>
	int MaxLength { get; }

	/// <summary>
	/// Gets a value indicating whether the field must be filled.
	/// </summary>
	/// <value><see langword="true"/> for a required field; otherwise, <see langword="false"/>.</value>
	bool IsRequired { get; }

	/// <summary>
	/// Gets a value indicating whether the field accepts only numbers.
	/// </summary>
	/// <value><see langword="true"/> for a numeric field; otherwise, <see langword="false"/>.</value>
	bool IsNumerical { get; }

	/// <summary>
	/// Gets or sets the position of the text cursor.
	/// </summary>
	/// <value>The zero-based cursor position.</value>
	int CaretPosition { get; set; }
}
