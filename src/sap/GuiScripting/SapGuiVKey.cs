// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// The virtual keys that <see cref="ISapGuiSession.SendVKey"/> and <see cref="ISapGuiWindow.SendVKey"/> can press.
/// </summary>
/// <remarks>
/// <para>
/// The values follow SAP's <c>GUI_FKEY</c> table and name the physical key combination. Semantic aliases such as "back" or "execute" are exposed as helper methods on
/// <see cref="ISapGuiSession"/> instead of duplicate enum values. F11 and Shift+F10 are omitted: F11 shares value 11 with Ctrl+S, and the meaning of value 22 is not verified.
/// </para>
/// </remarks>
public enum SapGuiVKey
{
	/// <summary>Enter.</summary>
	Enter = 0,

	/// <summary>F1.</summary>
	F1 = 1,

	/// <summary>F2.</summary>
	F2 = 2,

	/// <summary>F3.</summary>
	F3 = 3,

	/// <summary>F4.</summary>
	F4 = 4,

	/// <summary>F5.</summary>
	F5 = 5,

	/// <summary>F6.</summary>
	F6 = 6,

	/// <summary>F7.</summary>
	F7 = 7,

	/// <summary>F8.</summary>
	F8 = 8,

	/// <summary>F9.</summary>
	F9 = 9,

	/// <summary>F10.</summary>
	F10 = 10,

	/// <summary>Ctrl+S.</summary>
	CtrlS = 11,

	/// <summary>F12.</summary>
	F12 = 12,

	/// <summary>Shift+F1.</summary>
	ShiftF1 = 13,

	/// <summary>Shift+F2.</summary>
	ShiftF2 = 14,

	/// <summary>Shift+F3.</summary>
	ShiftF3 = 15,

	/// <summary>Shift+F4.</summary>
	ShiftF4 = 16,

	/// <summary>Shift+F5.</summary>
	ShiftF5 = 17,

	/// <summary>Shift+F6.</summary>
	ShiftF6 = 18,

	/// <summary>Shift+F7.</summary>
	ShiftF7 = 19,

	/// <summary>Shift+F8.</summary>
	ShiftF8 = 20,

	/// <summary>Shift+F9.</summary>
	ShiftF9 = 21,

	/// <summary>Shift+F10, which SAP GUI uses to open the context menu.</summary>
	ShiftF10 = 22,

	/// <summary>Shift+F11.</summary>
	ShiftF11 = 23,

	/// <summary>Shift+F12.</summary>
	ShiftF12 = 24,

	/// <summary>Ctrl+F1.</summary>
	CtrlF1 = 25,

	/// <summary>Ctrl+F2.</summary>
	CtrlF2 = 26,

	/// <summary>Ctrl+F3.</summary>
	CtrlF3 = 27,

	/// <summary>Ctrl+F4.</summary>
	CtrlF4 = 28,

	/// <summary>Ctrl+F5.</summary>
	CtrlF5 = 29,

	/// <summary>Ctrl+F6.</summary>
	CtrlF6 = 30,

	/// <summary>Ctrl+F7.</summary>
	CtrlF7 = 31,

	/// <summary>Ctrl+F8.</summary>
	CtrlF8 = 32,

	/// <summary>Ctrl+F9.</summary>
	CtrlF9 = 33,

	/// <summary>Ctrl+F10.</summary>
	CtrlF10 = 34,

	/// <summary>Ctrl+F11.</summary>
	CtrlF11 = 35,

	/// <summary>Ctrl+F12.</summary>
	CtrlF12 = 36,

	/// <summary>Ctrl+Shift+F1.</summary>
	CtrlShiftF1 = 37,

	/// <summary>Ctrl+Shift+F2.</summary>
	CtrlShiftF2 = 38,

	/// <summary>Ctrl+Shift+F3.</summary>
	CtrlShiftF3 = 39,

	/// <summary>Ctrl+Shift+F4.</summary>
	CtrlShiftF4 = 40,

	/// <summary>Ctrl+Shift+F5.</summary>
	CtrlShiftF5 = 41,

	/// <summary>Ctrl+Shift+F6.</summary>
	CtrlShiftF6 = 42,

	/// <summary>Ctrl+Shift+F7.</summary>
	CtrlShiftF7 = 43,

	/// <summary>Ctrl+Shift+F8.</summary>
	CtrlShiftF8 = 44,

	/// <summary>Ctrl+Shift+F9.</summary>
	CtrlShiftF9 = 45,

	/// <summary>Ctrl+Shift+F10.</summary>
	CtrlShiftF10 = 46,

	/// <summary>Ctrl+Shift+F11.</summary>
	CtrlShiftF11 = 47,

	/// <summary>Ctrl+Shift+F12.</summary>
	CtrlShiftF12 = 48,

	/// <summary>Ctrl+E.</summary>
	CtrlE = 70,

	/// <summary>Ctrl+F.</summary>
	CtrlF = 71,

	/// <summary>Ctrl+/.</summary>
	CtrlSlash = 72,

	/// <summary>Ctrl+\.</summary>
	CtrlBackslash = 73,

	/// <summary>Ctrl+N.</summary>
	CtrlN = 74,

	/// <summary>Ctrl+O.</summary>
	CtrlO = 75,

	/// <summary>Ctrl+X.</summary>
	CtrlX = 76,

	/// <summary>Ctrl+C.</summary>
	CtrlC = 77,

	/// <summary>Ctrl+V.</summary>
	CtrlV = 78,

	/// <summary>Ctrl+Z.</summary>
	CtrlZ = 79,

	/// <summary>Ctrl+Page Up.</summary>
	CtrlPageUp = 80,

	/// <summary>Page Up.</summary>
	PageUp = 81,

	/// <summary>Page Down.</summary>
	PageDown = 82,

	/// <summary>Ctrl+Page Down.</summary>
	CtrlPageDown = 83,

	/// <summary>Ctrl+G.</summary>
	CtrlG = 84,

	/// <summary>Ctrl+R.</summary>
	CtrlR = 85,

	/// <summary>Ctrl+P.</summary>
	CtrlP = 86,
}
