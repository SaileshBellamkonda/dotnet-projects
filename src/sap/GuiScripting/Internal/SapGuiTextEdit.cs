// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// A multi-line text editor.
/// </summary>
internal sealed class SapGuiTextEdit : SapGuiComponent, ISapGuiTextEdit
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiTextEdit"/> class.</summary>
	/// <param name="session">The session that owns the component.</param>
	/// <param name="comObject">The COM component.</param>
	/// <param name="componentType">The component type.</param>
	internal SapGuiTextEdit(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	private protected override string ContextMenuMember => SapGuiMembers.CONTEXT_MENU;

	/// <inheritdoc />
	public int LineCount => Dispatcher.GetInt32(ComObject, SapGuiMembers.LINE_COUNT);

	/// <inheritdoc />
	public string GetLineText(int line)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(line);

		return Convert.ToString(Dispatcher.Invoke(ComObject, SapGuiMembers.GET_LINE_TEXT, line), CultureInfo.InvariantCulture) ?? string.Empty;
	}

	/// <inheritdoc />
	public void SetSelection(int startIndex, int endIndex)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(startIndex);
		ArgumentOutOfRangeException.ThrowIfLessThan(endIndex, startIndex);

		Dispatcher.Invoke(ComObject, SapGuiMembers.SET_SELECTION_INDEXES, startIndex, endIndex);
		WaitReady();
	}
}
