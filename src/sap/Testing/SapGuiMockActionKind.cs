// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// The kinds of action that a <see cref="SapGuiMock"/> records.
/// </summary>
public enum SapGuiMockActionKind
{
	/// <summary>A transaction was started.</summary>
	Transaction = 0,

	/// <summary>A command field command was sent.</summary>
	Command = 1,

	/// <summary>A virtual key was sent.</summary>
	Key = 2,

	/// <summary>A button was pressed.</summary>
	Press = 3,

	/// <summary>A tab, menu, radio button, tree node or context menu item was selected.</summary>
	Select = 4,

	/// <summary>A cell or item was clicked.</summary>
	Click = 5,

	/// <summary>A cell, node or item was double-clicked.</summary>
	DoubleClick = 6,

	/// <summary>A value was written into a control.</summary>
	Input = 7,

	/// <summary>A user logged on.</summary>
	Logon = 8,
}
