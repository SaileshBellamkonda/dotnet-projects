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
public interface ISapGuiSession : IDisposable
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
	/// Starts a transaction.
	/// </summary>
	/// <param name="transactionCode">The transaction code. A leading <c>/n</c> or <c>/N</c> is removed before the code is sent in the form that replaces the current transaction.</param>
	/// <remarks>
	/// <para>
	/// When SAP answers with a system message popup, such as "Cannot start transaction", a <see cref="SapGuiPopupException"/> is raised and the popup stays open. The
	/// helper does not inspect the status bar; call <see cref="ThrowIfStatusError"/> to detect an unknown or unauthorized transaction.
	/// </para>
	/// </remarks>
	void StartTransaction(string transactionCode);

	/// <summary>
	/// Ends the current transaction and returns to the SAP Easy Access screen.
	/// </summary>
	void EndTransaction();

	/// <summary>
	/// Sends a command to the command field, such as <c>/nSE16</c> or <c>/o</c>.
	/// </summary>
	/// <param name="command">The command text.</param>
	/// <remarks>
	/// <para>
	/// A system message popup raises a <see cref="SapGuiPopupException"/>, as for <see cref="StartTransaction"/>.
	/// </para>
	/// </remarks>
	void SendCommand(string command);

	/// <summary>
	/// Presses a virtual key on the active window.
	/// </summary>
	/// <param name="key">The key to press.</param>
	/// <remarks>
	/// <para>
	/// A key that the active screen does not allow raises a <see cref="SapGuiException"/> instead of being ignored.
	/// </para>
	/// </remarks>
	void SendVKey(SapGuiVKey key);

	/// <summary>
	/// Presses Enter.
	/// </summary>
	void PressEnter();

	/// <summary>
	/// Presses the Back function (F3).
	/// </summary>
	void PressBack();

	/// <summary>
	/// Presses the Execute function (F8).
	/// </summary>
	void PressExecute();

	/// <summary>
	/// Presses the Save function (Ctrl+S).
	/// </summary>
	void PressSave();

	/// <summary>
	/// Presses the Cancel function (F12).
	/// </summary>
	void PressCancel();

	/// <summary>
	/// Determines whether the active window currently allows a standard command.
	/// </summary>
	/// <param name="command">The command to test.</param>
	/// <returns><see langword="true"/> when the command is allowed; otherwise, <see langword="false"/>.</returns>
	bool CanExecute(SapGuiCommand command);

	/// <summary>
	/// Runs a standard toolbar command, such as find or next page, on the active window.
	/// </summary>
	/// <param name="command">The command to run.</param>
	/// <remarks>
	/// <para>
	/// A command that the active screen does not allow raises a <see cref="SapGuiException"/>. Some commands open a popup, for example
	/// <see cref="SapGuiCommand.Print"/> and <see cref="SapGuiCommand.Find"/>; see <see cref="GetPopup"/>.
	/// </para>
	/// </remarks>
	void Execute(SapGuiCommand command);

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
	/// Finds a component by ID.
	/// </summary>
	/// <param name="id">The component ID relative to the session, for example <c>wnd[0]/usr/txtRSYST-BNAME</c>.</param>
	/// <returns>The component, wrapped in the most specific interface that its type maps to; <see cref="ISapGuiComponent"/> for an unrecognized type.</returns>
	/// <remarks>
	/// <para>
	/// A missing component raises a <see cref="SapGuiComponentNotFoundException"/>.
	/// </para>
	/// </remarks>
	ISapGuiComponent FindById(string id);

	/// <summary>
	/// Finds a component by ID as a typed wrapper.
	/// </summary>
	/// <typeparam name="T">The typed interface to return, for example <see cref="ISapGuiTextField"/>.</typeparam>
	/// <param name="id">The component ID relative to the session.</param>
	/// <returns>The component as <typeparamref name="T"/>.</returns>
	/// <remarks>
	/// <para>
	/// A missing component raises a <see cref="SapGuiComponentNotFoundException"/>; a component of another type raises a <see cref="SapGuiComponentTypeMismatchException"/>.
	/// </para>
	/// </remarks>
	T FindById<T>(string id)
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Finds a component by ID as a typed wrapper without raising when it is missing.
	/// </summary>
	/// <typeparam name="T">The typed interface to return.</typeparam>
	/// <param name="id">The component ID relative to the session.</param>
	/// <param name="component">When the method returns <see langword="true"/>, the component; otherwise, <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the component exists and is a <typeparamref name="T"/>; otherwise, <see langword="false"/>.</returns>
	bool TryFindById<T>(string id, [NotNullWhen(true)] out T? component)
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Waits until a component of a given type exists and returns it.
	/// </summary>
	/// <typeparam name="T">The typed interface to return.</typeparam>
	/// <param name="id">The component ID relative to the session.</param>
	/// <param name="timeout">The longest time to wait, or <see langword="null"/> to use <see cref="SapGuiScriptingOptions.DefaultTimeout"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting.</param>
	/// <returns>The component as <typeparamref name="T"/>.</returns>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// <para>
	/// The wait raises a <see cref="SapGuiTimeoutException"/> when the timeout elapses.
	/// </para>
	/// </remarks>
	T WaitForComponent<T>(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Waits until a component no longer exists.
	/// </summary>
	/// <param name="id">The component ID relative to the session.</param>
	/// <param name="timeout">The longest time to wait, or <see langword="null"/> to use <see cref="SapGuiScriptingOptions.DefaultTimeout"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting.</param>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// <para>
	/// The wait raises a <see cref="SapGuiTimeoutException"/> when the timeout elapses.
	/// </para>
	/// </remarks>
	void WaitUntilGone(string id, TimeSpan? timeout = null, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds a component in the user area of the main window by the text of its label.
	/// </summary>
	/// <typeparam name="T">The typed interface of the component to return.</typeparam>
	/// <param name="label">The label text, in the logon language.</param>
	/// <returns>The component as <typeparamref name="T"/>.</returns>
	/// <remarks>
	/// <para>
	/// The component is the one nearest to the right of the label on the same line; a check box or radio button is also found by its own text. The label text is
	/// localized, so the lookup is only as stable as the logon language. Prefer <see cref="FindById{T}"/> where an ID is available.
	/// </para>
	/// </remarks>
	T FindByLabel<T>(string label)
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Finds every component of a type below a container.
	/// </summary>
	/// <typeparam name="T">The typed interface of the components to return; <see cref="ISapGuiComponent"/> for all of them.</typeparam>
	/// <param name="name">The name that a component must have, such as <c>RSYST-BNAME</c>, compared without regard to case; <see langword="null"/> for any name.</param>
	/// <param name="rootId">The ID of the container to search; the whole main window by default, which includes docked controls such as a grid beside the user area.</param>
	/// <returns>The components, each container before its children; empty when none matches.</returns>
	IReadOnlyList<T> FindAll<T>(string? name = null, string rootId = "wnd[0]")
		where T : class, ISapGuiComponent;

	/// <summary>
	/// Gets the popup that is currently open.
	/// </summary>
	/// <returns>The popup, or <see langword="null"/> when the active window is the main window.</returns>
	/// <remarks>
	/// <para>
	/// A popup is recognized by the type of the active window, never by its title or text.
	/// </para>
	/// </remarks>
	ISapGuiPopup? GetPopup();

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
	/// Releases every component wrapper that this session has handed out so far.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Use it in long loops to free COM objects early. Wrappers released this way must not be used afterwards.
	/// </para>
	/// </remarks>
	void ReleaseComponents();
}
