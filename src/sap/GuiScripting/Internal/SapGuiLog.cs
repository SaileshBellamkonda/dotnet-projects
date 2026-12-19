// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Source-generated log messages of the library.
/// </summary>
/// <remarks>
/// <para>
/// Debug carries the late-bound member name and component IDs, Information carries navigation, and Warning carries retries, timeouts, and popups. Field values, command
/// text, and logon data are never part of a message.
/// </para>
/// </remarks>
internal static partial class SapGuiLog
{
	/// <summary>Logs a late-bound call.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="member">The COM member name.</param>
	[LoggerMessage(LogLevel.Debug, "SAP GUI late-bound call {Member}.")]
	internal static partial void Call(ILogger logger, string member);

	/// <summary>Logs that SAP GUI rejected a call as busy and that it will be retried.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="member">The COM member name.</param>
	/// <param name="attempt">The number of the retry that follows.</param>
	/// <param name="maxRetries">The configured number of retries.</param>
	[LoggerMessage(LogLevel.Warning, "SAP GUI rejected call {Member} as busy; retry {Attempt} of {MaxRetries}.")]
	internal static partial void CallRejected(ILogger logger, string member, int attempt, int maxRetries);

	/// <summary>Logs that a wait timed out.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="condition">The awaited condition.</param>
	/// <param name="timeout">The timeout that elapsed.</param>
	[LoggerMessage(LogLevel.Warning, "Timed out after {Timeout} waiting for {Condition}.")]
	internal static partial void WaitTimedOut(ILogger logger, string condition, TimeSpan timeout);

	/// <summary>Logs a component lookup.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="componentId">The component ID.</param>
	[LoggerMessage(LogLevel.Debug, "Looking up component {ComponentId}.")]
	internal static partial void ComponentLookup(ILogger logger, string componentId);

	/// <summary>Logs that a transaction was started.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="transaction">The transaction code.</param>
	[LoggerMessage(LogLevel.Information, "Starting transaction {Transaction}.")]
	internal static partial void TransactionStarted(ILogger logger, string transaction);

	/// <summary>Logs that the current transaction was ended.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(LogLevel.Information, "Ending the current transaction.")]
	internal static partial void TransactionEnded(ILogger logger);

	/// <summary>Logs that a command was sent to the command field.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(LogLevel.Information, "Sending a command to the command field.")]
	internal static partial void CommandSent(ILogger logger);

	/// <summary>Logs that a popup window is open.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="windowType">The type of the popup window.</param>
	[LoggerMessage(LogLevel.Warning, "A popup window of type {WindowType} is open.")]
	internal static partial void PopupOpen(ILogger logger, SapGuiComponentType windowType);

	/// <summary>Logs that a logon started.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(LogLevel.Information, "Logging on at the logon screen.")]
	internal static partial void LogonStarted(ILogger logger);

	/// <summary>Logs the outcome of a logon.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="status">The outcome.</param>
	[LoggerMessage(LogLevel.Information, "Logon finished with status {Status}.")]
	internal static partial void LogonFinished(ILogger logger, SapGuiLogonStatus status);

	/// <summary>Logs that a logon dialog could not be cancelled.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exception">The failure.</param>
	[LoggerMessage(LogLevel.Warning, "A logon dialog could not be cancelled.")]
	internal static partial void LogonDialogNotCancelled(ILogger logger, Exception exception);

	/// <summary>Logs that the multiple-logon dialog was answered.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="action">The action that was chosen.</param>
	[LoggerMessage(LogLevel.Warning, "The multiple-logon dialog appeared; answering with {Action}.")]
	internal static partial void MultipleLogonAnswered(ILogger logger, SapGuiMultipleLogonAction action);

	/// <summary>Logs that an additional session was requested.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(LogLevel.Information, "Creating an additional session.")]
	internal static partial void SessionCreating(ILogger logger);

	/// <summary>Logs that a connection is being closed.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(LogLevel.Information, "Closing a connection.")]
	internal static partial void ConnectionClosing(ILogger logger);

	/// <summary>Logs that a session is being closed.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(LogLevel.Information, "Closing a session.")]
	internal static partial void SessionClosing(ILogger logger);

	/// <summary>Logs that the STA dispatcher thread started.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(LogLevel.Debug, "The SAP GUI STA dispatcher thread started.")]
	internal static partial void StaThreadStarted(ILogger logger);

	/// <summary>Logs that the STA dispatcher thread stopped.</summary>
	/// <param name="logger">The logger.</param>
	[LoggerMessage(LogLevel.Debug, "The SAP GUI STA dispatcher thread stopped.")]
	internal static partial void StaThreadStopped(ILogger logger);
}
