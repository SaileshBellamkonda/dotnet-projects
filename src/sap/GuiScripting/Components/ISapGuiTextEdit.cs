// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A multi-line text editor, such as the one for a long text or a message body.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ISapGuiComponent.Text"/> gets or sets the whole content.
/// </para>
/// </remarks>
public interface ISapGuiTextEdit : ISapGuiComponent
{
	/// <summary>
	/// Gets the number of lines.
	/// </summary>
	/// <value>The line count.</value>
	int LineCount { get; }

	/// <summary>
	/// Gets the text of one line.
	/// </summary>
	/// <param name="line">The zero-based line index.</param>
	/// <returns>The line text.</returns>
	string GetLineText(int line);

	/// <summary>
	/// Selects a range of the text; equal positions place the cursor.
	/// </summary>
	/// <param name="startIndex">The zero-based character position where the selection starts.</param>
	/// <param name="endIndex">The zero-based character position where the selection ends.</param>
	void SetSelection(int startIndex, int endIndex);
}
