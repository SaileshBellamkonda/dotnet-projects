// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Attaches to the running SAP GUI for Windows and returns its scripting application.
/// </summary>
/// <remarks>
/// <para>
/// The connector is the entry point of the library and is registered by <c>AddSapGuiScripting</c>. It reads the release of the attached SAP GUI and refuses any release
/// outside <see cref="SupportedVersions"/>.
/// </para>
/// <para>
/// <see cref="Connect"/> raises <see cref="SapGuiScriptingUnavailableException"/> when SAP Logon is not running or scripting is unavailable, and
/// <see cref="UnsupportedSapGuiVersionException"/> when the release is outside the supported range. Consumers must target a <c>-windows</c> framework, and hosts must not be
/// published trimmed or ahead-of-time compiled, because the library relies on built-in COM interop.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using ISapGuiApplication application = connector.Connect();
/// using ISapGuiSession? session = application.ActiveSession;
/// </code>
/// </example>
public interface ISapGuiConnector
{
	/// <summary>
	/// Gets the SAP GUI releases that <see cref="Connect"/> accepts.
	/// </summary>
	/// <value>The inclusive range from <see cref="SapGuiScriptingOptions.SupportedVersions"/>.</value>
	SapGuiVersionRange SupportedVersions { get; }

	/// <summary>
	/// Attaches to the running SAP GUI and returns its scripting application.
	/// </summary>
	/// <returns>The application wrapper. The caller owns it and disposes it to release the COM objects behind it.</returns>
	/// <remarks>
	/// <para>
	/// Every object obtained from one call is thread-affine: use it only on the calling thread and never share it across threads. A single-threaded apartment (STA) is
	/// recommended; attaching and reading also works from a multithreaded apartment while SAP GUI is idle, but a busy SAP GUI can reject calls there (see
	/// <see cref="SapGuiScriptingOptions.CallRejectedRetryCount"/>). Use <see cref="ISapGuiStaDispatcher"/> to host the work on a dedicated STA thread.
	/// </para>
	/// <para>
	/// The caller must run in the interactive user's logon session; a Windows service or a SYSTEM account cannot attach. When the SAP GUI option to warn on attach is enabled,
	/// SAP GUI shows a prompt that blocks an unattended attach until it is answered.
	/// </para>
	/// </remarks>
	ISapGuiApplication Connect();
}
