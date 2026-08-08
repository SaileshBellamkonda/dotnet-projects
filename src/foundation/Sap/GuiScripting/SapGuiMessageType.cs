// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Classifies a status bar message.
/// </summary>
/// <remarks>
/// <para>
/// The values map the single-letter message types that SAP GUI reports. An unrecognized letter is treated as <see cref="None"/>.
/// </para>
/// </remarks>
public enum SapGuiMessageType
{
	/// <summary>The status bar is empty or carries an unrecognized type.</summary>
	None = 0,

	/// <summary>A success message (<c>S</c>).</summary>
	Success = 1,

	/// <summary>A warning (<c>W</c>).</summary>
	Warning = 2,

	/// <summary>An error (<c>E</c>).</summary>
	Error = 3,

	/// <summary>An information message (<c>I</c>).</summary>
	Information = 4,

	/// <summary>An abort message (<c>A</c>).</summary>
	Abort = 5,
}
