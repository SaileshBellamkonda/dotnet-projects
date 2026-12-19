// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Settings of the screen capture that the library takes when a session operation fails or a logon is refused.
/// </summary>
/// <remarks>
/// <para>
/// A capture is attached to <see cref="SapGuiException.ScreenCapture"/> or <see cref="SapGuiLogonResult.ScreenCapture"/>. It shows what the screen showed, which can include
/// personal or confidential data, so it is off by default. Treat captured files as you treat the data of the SAP system.
/// </para>
/// </remarks>
public sealed class SapGuiFailureCaptureOptions
{
	/// <summary>
	/// Gets or sets a value indicating whether a failure captures the screen.
	/// </summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool Enabled { get; set; }

	/// <summary>
	/// Gets or sets the folder that each capture is also written to.
	/// </summary>
	/// <value>A folder path, which is created on first use, or <see langword="null"/> to keep captures in memory only.</value>
	public string? Directory { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether a capture holds an image of the active window.
	/// </summary>
	/// <value>The default is <see langword="true"/>.</value>
	public bool IncludeScreenshot { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating whether a capture lists the controls of the active window.
	/// </summary>
	/// <value>The default is <see langword="true"/>.</value>
	public bool IncludeScreenDetails { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating whether the listed controls carry what was entered into them.
	/// </summary>
	/// <value>The default is <see langword="true"/>. Password fields are never read. The screenshot is not affected.</value>
	public bool IncludeFieldValues { get; set; } = true;
}
