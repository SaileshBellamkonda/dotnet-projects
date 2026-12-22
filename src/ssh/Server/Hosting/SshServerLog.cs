// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The log messages of the server, with the event ids from 18200 on. None carries what a peer sent; the address of a
/// peer is the only thing of it that is written.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshServerLog
{
	[LocalizedLoggerMessage(18200, LogLevel.Information, "The server listens on {EndPoint}.")]
	public static partial void Listening(ILogger? logger, string? endPoint);

	[LocalizedLoggerMessage(18201, LogLevel.Warning, "Accepting a connection failed; the listener goes on.")]
	public static partial void AcceptFailed(ILogger? logger, Exception exception);

	[LocalizedLoggerMessage(18202, LogLevel.Error, "The listener is closed, so no further connection is accepted.")]
	public static partial void ListenerLost(ILogger? logger, Exception exception);

	// Peers can bring these about as often as they like, so they are not louder than this.
	[LocalizedLoggerMessage(18203, LogLevel.Debug, "A connection from {EndPoint} was refused: {Reason}.")]
	public static partial void Refused(ILogger? logger, string? endPoint, SshDisconnectReason reason);

	[LocalizedLoggerMessage(18204, LogLevel.Debug, "Connection {ConnectionId} ended: {Reason}.")]
	public static partial void Ended(ILogger? logger, string connectionId, SshDisconnectReason? reason);

	[LocalizedLoggerMessage(18205, LogLevel.Error, "Connection {ConnectionId} failed.")]
	public static partial void Failed(ILogger? logger, Exception exception, string connectionId);

	[LocalizedLoggerMessage(18206, LogLevel.Warning, "A session program failed.")]
	public static partial void ProgramFailed(ILogger? logger, Exception exception);

	[LocalizedLoggerMessage(18207, LogLevel.Warning, "An authorization policy failed, so the request is refused.")]
	public static partial void PolicyFailed(ILogger? logger, Exception exception);

	[LocalizedLoggerMessage(18208, LogLevel.Warning, "Something of connection {ConnectionId} did not end in time and was left behind.")]
	public static partial void LeftBehind(ILogger? logger, string connectionId);

	[LocalizedLoggerMessage(18209, LogLevel.Warning, "Closing the listener failed.")]
	public static partial void CloseFailed(ILogger? logger, Exception exception);

	[LocalizedLoggerMessage(18210, LogLevel.Warning, "The system could not say whether an account is an administrator (error {Code}), so it is taken for one.")]
	public static partial void AccountLookupFailed(ILogger? logger, int code);

	[LocalizedLoggerMessage(18211, LogLevel.Warning, "A subsystem failed.")]
	public static partial void SubsystemFailed(ILogger? logger, Exception exception);

	[LocalizedLoggerMessage(18212, LogLevel.Warning, "The listener did not stop in time and was left behind.")]
	public static partial void ListenerLeftBehind(ILogger? logger);

	[LocalizedLoggerMessage(18213, LogLevel.Warning, "An address policy or the attempt guard did not answer for a connection, so it is refused.")]
	public static partial void AdmissionFailed(ILogger? logger, Exception exception);
}
