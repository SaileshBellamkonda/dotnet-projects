// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// The common session operations for an <see cref="ISapGuiAsyncSession"/>. Each is one call on the session's thread.
/// </summary>
public static class SapGuiAsyncSessionExtensions
{
	/// <summary>Reads the session information.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the information.</returns>
	public static Task<SapGuiSessionInfo> GetInfoAsync(this ISapGuiAsyncSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(static sap => sap.Info, cancellationToken);
	}

	/// <summary>Reads the status bar.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status message.</returns>
	public static Task<SapGuiStatusMessage> GetStatusBarAsync(this ISapGuiAsyncSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(static sap => sap.StatusBar, cancellationToken);
	}

	/// <summary>Starts a transaction.</summary>
	/// <param name="session">The session.</param>
	/// <param name="transactionCode">The transaction code.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the screen is ready.</returns>
	public static Task StartTransactionAsync(this ISapGuiAsyncSession session, string transactionCode, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(sap => sap.StartTransaction(transactionCode), cancellationToken);
	}

	/// <summary>Ends the current transaction.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the screen is ready.</returns>
	public static Task EndTransactionAsync(this ISapGuiAsyncSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(static sap => sap.EndTransaction(), cancellationToken);
	}

	/// <summary>Sends a command field command.</summary>
	/// <param name="session">The session.</param>
	/// <param name="command">The command.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the screen is ready.</returns>
	public static Task SendCommandAsync(this ISapGuiAsyncSession session, string command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(sap => sap.SendCommand(command), cancellationToken);
	}

	/// <summary>Sends a virtual key to the active window.</summary>
	/// <param name="session">The session.</param>
	/// <param name="key">The key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the screen is ready.</returns>
	public static Task SendVKeyAsync(this ISapGuiAsyncSession session, SapGuiVKey key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(sap => sap.SendVKey(key), cancellationToken);
	}

	/// <summary>Presses Enter on the active window.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the screen is ready.</returns>
	public static Task PressEnterAsync(this ISapGuiAsyncSession session, CancellationToken cancellationToken = default) =>
		session.SendVKeyAsync(SapGuiVKey.Enter, cancellationToken);

	/// <summary>Runs a standard command such as Save or Back.</summary>
	/// <param name="session">The session.</param>
	/// <param name="command">The command.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the screen is ready.</returns>
	public static Task ExecuteAsync(this ISapGuiAsyncSession session, SapGuiCommand command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(sap => sap.Execute(command), cancellationToken);
	}

	/// <summary>Raises an exception when the status bar shows an error.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the status bar was checked.</returns>
	public static Task ThrowIfStatusErrorAsync(this ISapGuiAsyncSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(static sap => sap.ThrowIfStatusError(), cancellationToken);
	}

	/// <summary>Reads the text of a component.</summary>
	/// <param name="session">The session.</param>
	/// <param name="id">The component ID.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the text.</returns>
	public static Task<string> GetTextAsync(this ISapGuiAsyncSession session, string id, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(sap => sap.FindById(id).Text, cancellationToken);
	}

	/// <summary>Writes the text of a component.</summary>
	/// <param name="session">The session.</param>
	/// <param name="id">The component ID.</param>
	/// <param name="text">The text.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the text is written.</returns>
	public static Task SetTextAsync(this ISapGuiAsyncSession session, string id, string text, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(text);
		return session.RunAsync(sap => { sap.FindById(id).Text = text; }, cancellationToken);
	}

	/// <summary>Presses a button.</summary>
	/// <param name="session">The session.</param>
	/// <param name="id">The button ID.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the screen is ready.</returns>
	public static Task PressAsync(this ISapGuiAsyncSession session, string id, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(sap => sap.FindById<ISapGuiButton>(id).Press(), cancellationToken);
	}

	/// <summary>Captures what the active window shows.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the capture.</returns>
	public static Task<SapGuiScreenCapture> CaptureScreenAsync(this ISapGuiAsyncSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(static sap => sap.CaptureScreen(), cancellationToken);
	}

	/// <summary>Logs off, which closes the connection.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the connection is closed.</returns>
	public static Task LogoffAsync(this ISapGuiAsyncSession session, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		return session.RunAsync(static sap => sap.Logoff(), cancellationToken);
	}
}
