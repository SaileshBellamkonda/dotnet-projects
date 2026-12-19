// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// The standard functions of the SAP GUI toolbar that <see cref="ISapGuiSession.Execute"/> can run.
/// </summary>
/// <remarks>
/// <para>
/// Each command is sent as the virtual key that SAP assigns to the function, so it works in every logon language. A screen allows only some of them; test with
/// <see cref="ISapGuiSession.CanExecute"/>. To log off without a confirmation popup, use <see cref="ISapGuiSession.Logoff"/> instead of <see cref="Exit"/>.
/// </para>
/// </remarks>
public enum SapGuiCommand
{
	/// <summary>Save (Ctrl+S).</summary>
	Save = 0,

	/// <summary>Back (F3).</summary>
	Back = 1,

	/// <summary>Exit (Shift+F3). On the SAP Easy Access screen this asks to log off.</summary>
	Exit = 2,

	/// <summary>Cancel (F12).</summary>
	Cancel = 3,

	/// <summary>Print (Ctrl+P).</summary>
	Print = 4,

	/// <summary>Find (Ctrl+F).</summary>
	Find = 5,

	/// <summary>Find next (Ctrl+G).</summary>
	FindNext = 6,

	/// <summary>Scroll to the first page (Ctrl+Page Up).</summary>
	FirstPage = 7,

	/// <summary>Scroll to the previous page (Page Up).</summary>
	PreviousPage = 8,

	/// <summary>Scroll to the next page (Page Down).</summary>
	NextPage = 9,

	/// <summary>Scroll to the last page (Ctrl+Page Down).</summary>
	LastPage = 10,
}
