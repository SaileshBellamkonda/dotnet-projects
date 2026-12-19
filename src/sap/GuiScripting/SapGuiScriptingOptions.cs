// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Configures the SAP GUI scripting connector.
/// </summary>
/// <remarks>
/// <para>
/// The defaults describe the validated configuration: releases 8.00 through 8.10, a 30 second wait bound, a 200 millisecond poll interval, and five retries of a rejected COM
/// call. An internal validator rejects a <see cref="SupportedVersions"/> range wider than the validated one and non-positive or inconsistent timing values when the host
/// starts.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddSapGuiScripting(options =&gt; options.SupportedVersions = new SapGuiVersionRange(new SapGuiVersion(8, 10), new SapGuiVersion(8, 10)));
/// </code>
/// </example>
public sealed class SapGuiScriptingOptions
{
	/// <summary>
	/// The range of SAP GUI releases that the library accepts.
	/// </summary>
	internal static SapGuiVersionRange ValidatedRange { get; } = new(new SapGuiVersion(7, 40), new SapGuiVersion(8, 10));

	/// <summary>
	/// Gets or sets the SAP GUI releases that <see cref="ISapGuiConnector.Connect"/> accepts.
	/// </summary>
	/// <value>
	/// An inclusive range that defaults to releases 7.40 through 8.10. The range may be narrowed but not widened.
	/// </value>
	/// <remarks>
	/// A range that reaches outside those releases fails options validation at startup.
	/// </remarks>
	public SapGuiVersionRange SupportedVersions { get; set; } = ValidatedRange;

	/// <summary>
	/// Gets or sets the default time that waiting helpers poll before they raise a <see cref="SapGuiTimeoutException"/>.
	/// </summary>
	/// <value>
	/// A positive duration. The default is 30 seconds.
	/// </value>
	/// <remarks>
	/// Waiting helpers accept a per-call timeout that overrides this value.
	/// </remarks>
	public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets or sets the interval between polls while waiting for SAP GUI and between retries of a rejected COM call.
	/// </summary>
	/// <value>
	/// A positive duration that does not exceed <see cref="DefaultTimeout"/>. The default is 200 milliseconds.
	/// </value>
	public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(200);

	/// <summary>
	/// Gets or sets how often a COM call that SAP GUI rejects as busy is retried before the failure surfaces.
	/// </summary>
	/// <value>
	/// A number from 0 to 100. The default is 5. A value of 0 disables retrying.
	/// </value>
	/// <remarks>
	/// Only <c>RPC_E_CALL_REJECTED</c> and <c>RPC_E_SERVERCALL_RETRYLATER</c> are retried, <see cref="PollInterval"/> apart.
	/// </remarks>
	public int CallRejectedRetryCount { get; set; } = 5;

	/// <summary>
	/// Gets or sets a value indicating whether windows that the library opens are minimized to the taskbar.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to minimize the windows of new connections and of sessions that <see cref="ISapGuiSession.CreateSession"/> opens; otherwise,
	/// <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// <para>
	/// SAP GUI has no headless mode: a minimized window still needs SAP Logon and an interactive Windows session. Scripting keeps working while the window is minimized.
	/// </para>
	/// </remarks>
	public bool IconifyNewWindows { get; set; }

	/// <summary>
	/// Gets or sets how long <see cref="ISapGuiConnector.Connect"/> waits for SAP Logon to become available, for example right after it was started.
	/// </summary>
	/// <value>
	/// Zero, the default, to fail at once; otherwise, the longest time to try, at <see cref="PollInterval"/>.
	/// </value>
	public TimeSpan ConnectTimeout { get; set; }

	/// <summary>
	/// Gets the settings of the screen capture that is taken when something fails.
	/// </summary>
	/// <value>The settings. The capture is off by default.</value>
	public SapGuiFailureCaptureOptions FailureCapture { get; } = new();
}
