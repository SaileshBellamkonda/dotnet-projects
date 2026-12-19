// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A window of a session: the main window or a popup.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ISapGuiSession.MainWindow"/> and <see cref="ISapGuiSession.ActiveWindow"/> return this interface. A modal or message window is additionally an
/// <see cref="ISapGuiPopup"/>.
/// </para>
/// </remarks>
public interface ISapGuiWindow : ISapGuiComponent
{
	/// <summary>
	/// Gets the title of the window.
	/// </summary>
	/// <value>The title bar text, in the logon language.</value>
	string Title { get; }

	/// <summary>
	/// Presses a virtual key in the window.
	/// </summary>
	/// <param name="key">The key to press.</param>
	/// <remarks>
	/// <para>
	/// A key that the window does not allow raises a <see cref="SapGuiException"/> instead of being ignored.
	/// </para>
	/// </remarks>
	void SendVKey(SapGuiVKey key);

	/// <summary>
	/// Determines whether the window currently allows a virtual key.
	/// </summary>
	/// <param name="key">The key to test.</param>
	/// <returns><see langword="true"/> when the key is allowed; otherwise, <see langword="false"/>.</returns>
	bool IsVKeyAllowed(SapGuiVKey key);

	/// <summary>
	/// Maximizes the window.
	/// </summary>
	void Maximize();

	/// <summary>
	/// Gets a value indicating whether the window is minimized.
	/// </summary>
	/// <value><see langword="true"/> while the window is minimized to the taskbar; otherwise, <see langword="false"/>.</value>
	bool IsIconified { get; }

	/// <summary>
	/// Minimizes the window to the taskbar.
	/// </summary>
	/// <remarks>
	/// <para>
	/// SAP GUI has no headless mode; this is the closest to it. Scripting keeps working while the window is minimized.
	/// </para>
	/// </remarks>
	void Iconify();

	/// <summary>
	/// Restores a minimized window.
	/// </summary>
	void Restore();

	/// <summary>
	/// Closes the window.
	/// </summary>
	void Close();

	/// <summary>
	/// Captures the window as an image.
	/// </summary>
	/// <param name="format">The image format. The default is <see cref="SapGuiImageFormat.Png"/>.</param>
	/// <returns>The encoded image bytes.</returns>
	/// <remarks>
	/// <para>
	/// SAP GUI renders nothing for a minimized window, so the window is restored for the capture and minimized again.
	/// </para>
	/// </remarks>
	byte[] HardCopy(SapGuiImageFormat format = SapGuiImageFormat.Png);
}
