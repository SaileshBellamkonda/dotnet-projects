// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// One SAP GUI session (a window with its own transaction) and the helpers that automate it.
/// </summary>
/// <remarks>
/// <para>
/// The wrapper releases the COM objects behind it on <see cref="IDisposable.Dispose"/>. Components that it hands out are not disposable: the session tracks them and releases
/// them on disposal, or earlier through <see cref="ReleaseComponents"/> in long loops. A component reference goes stale after every server round-trip, so look it up again
/// after navigating. The object is thread-affine; see <see cref="ISapGuiConnector.Connect"/>.
/// </para>
/// <para>
/// Every helper that triggers a server round-trip (navigation, virtual keys, pressing, selecting) waits until the session is no longer busy before it returns, bounded by
/// <see cref="SapGuiScriptingOptions.DefaultTimeout"/>. Helpers never inspect localized texts; use <see cref="StatusBar"/> and <see cref="ThrowIfStatusError"/> to check the
/// outcome. Component and popup handling that a helper performs is by component type, not by title.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// session.StartTransaction("VA03");
/// session.FindById&lt;ISapGuiTextField&gt;("wnd[0]/usr/ctxtVBAK-VBELN").Text = orderNumber;
/// session.PressEnter();
/// session.ThrowIfStatusError();
/// </code>
/// </example>
public partial interface ISapGuiSession : IDisposable
{
	/// <summary>
	/// Gets the component ID of the session.
	/// </summary>
	/// <value>The ID, for example <c>/app/con[0]/ses[0]</c>.</value>
	string Id { get; }

	/// <summary>
	/// Gets a snapshot of the system, user, and screen information.
	/// </summary>
	/// <value>A new snapshot on every read.</value>
	SapGuiSessionInfo Info { get; }

	/// <summary>
	/// Gets a value indicating whether the session is processing a request.
	/// </summary>
	/// <value><see langword="true"/> while a server round-trip is in flight; otherwise, <see langword="false"/>.</value>
	bool IsBusy { get; }

	/// <summary>
	/// Gets the status bar message of the main window.
	/// </summary>
	/// <value>A new snapshot on every read; <see cref="SapGuiMessageType.None"/> when the status bar is empty.</value>
	SapGuiStatusMessage StatusBar { get; }

	/// <summary>
	/// Gets the main window of the session.
	/// </summary>
	/// <value>The window <c>wnd[0]</c>.</value>
	ISapGuiWindow MainWindow { get; }

	/// <summary>
	/// Gets the window that currently has the focus.
	/// </summary>
	/// <value>The main window or, when a popup is open, the popup window.</value>
	ISapGuiWindow ActiveWindow { get; }

	/// <summary>
	/// Waits until the session is no longer busy.
	/// </summary>
	/// <param name="timeout">The longest time to wait, or <see langword="null"/> to use <see cref="SapGuiScriptingOptions.DefaultTimeout"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting.</param>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// <para>
	/// The wait polls <see cref="IsBusy"/> and raises a <see cref="SapGuiTimeoutException"/> when the timeout elapses.
	/// </para>
	/// </remarks>
	void WaitReady(TimeSpan? timeout = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Raises an error when the status bar reports an error or an abort message.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The check uses the language-independent message type; it raises a <see cref="SapGuiStatusMessageException"/> for <see cref="SapGuiMessageType.Error"/> and
	/// <see cref="SapGuiMessageType.Abort"/>.
	/// </para>
	/// </remarks>
	void ThrowIfStatusError();

	/// <summary>
	/// Opens an additional session on the same connection.
	/// </summary>
	/// <param name="timeout">The longest time to wait for the session to appear, or <see langword="null"/> to use <see cref="SapGuiScriptingOptions.DefaultTimeout"/>.</param>
	/// <returns>The new session. The caller may dispose it; otherwise it is released with the connection.</returns>
	/// <remarks>
	/// <para>
	/// SAP GUI does not return the new session, so the helper waits until a session ID appears that was not present before. It raises a
	/// <see cref="SapGuiTimeoutException"/> when none appears.
	/// </para>
	/// </remarks>
	ISapGuiSession CreateSession(TimeSpan? timeout = null);

	/// <summary>
	/// Logs on at the logon screen of the session.
	/// </summary>
	/// <param name="request">The credentials and options.</param>
	/// <returns>What happened; <see cref="SapGuiLogonResult.EnsureLoggedOn"/> turns a refusal into an exception.</returns>
	/// <remarks>
	/// <para>
	/// The helper fills the logon fields and presses Enter, or "New password" when <see cref="SapGuiLogonRequest.NewPassword"/> is set. It then answers the new-password and
	/// multiple-logon dialogs, and confirms system messages that hold the logon. A popup that SAP shows after a successful logon stays open. The passwords are never logged.
	/// </para>
	/// </remarks>
	SapGuiLogonResult Logon(SapGuiLogonRequest request);

	/// <summary>
	/// Logs off from the SAP system: closes the connection of the session, and with it every session of that connection.
	/// </summary>
	/// <remarks>
	/// <para>
	/// SAP GUI asks for no confirmation and unsaved data is lost. The session and the other sessions of the connection must not be used afterwards.
	/// </para>
	/// </remarks>
	void Logoff();

	/// <summary>
	/// Closes this session (window) and leaves the other sessions of the connection open.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Closing the only session of a connection logs off. Unsaved data of the session is lost. The session must not be used afterwards.
	/// </para>
	/// </remarks>
	void Close();

	/// <summary>
	/// Returns a JSON description of a component and its children, for diagnostics.
	/// </summary>
	/// <param name="id">The component ID relative to the session. The default is the main window.</param>
	/// <returns>The JSON text produced by SAP GUI.</returns>
	/// <remarks>
	/// <para>
	/// The dump contains screen content, including field values. Do not write it to a shared log without considering the data it holds.
	/// </para>
	/// <para>
	/// Older releases such as SAP GUI 7.40 do not have the underlying method; the call then raises a <see cref="SapGuiException"/>.
	/// </para>
	/// </remarks>
	string GetObjectTree(string id = "wnd[0]");

	/// <summary>
	/// Captures what the active window shows now: an image and its controls.
	/// </summary>
	/// <returns>The capture.</returns>
	/// <remarks>
	/// <para>
	/// It works whether or not <see cref="SapGuiScriptingOptions.FailureCapture"/> is enabled, and follows its other settings, including the folder to write to.
	/// </para>
	/// </remarks>
	SapGuiScreenCapture CaptureScreen();

	/// <summary>
	/// Releases every component wrapper that this session has handed out so far.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Use it in long loops to free COM objects early. Wrappers released this way must not be used afterwards.
	/// </para>
	/// </remarks>
	void ReleaseComponents();
}
