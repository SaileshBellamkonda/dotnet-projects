// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// The log messages of the client, with the event ids from 18300 on. None carries a host, a user, a command, what a peer
/// sent or what an error says; an error is named by its type.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshClientLog
{
	[LocalizedLoggerMessage(18300, LogLevel.Debug, "A connection was made and the user authenticated with {Method}.")]
	public static partial void Connected(ILogger? logger, string method);

	[LocalizedLoggerMessage(18301, LogLevel.Debug, "A connection was not made: {ErrorType}.")]
	public static partial void ConnectFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18302, LogLevel.Warning, "The server left {Count} keepalives unanswered, so the connection is ended.")]
	public static partial void KeepaliveLost(ILogger? logger, int count);

	[LocalizedLoggerMessage(18303, LogLevel.Debug, "Reconnect attempt {Number} is under way.")]
	public static partial void Reconnecting(ILogger? logger, int number);

	[LocalizedLoggerMessage(18304, LogLevel.Warning, "Reconnecting stopped at attempt {Number}, because the server or the login was refused: {ErrorType}.")]
	public static partial void ReconnectRefused(ILogger? logger, int number, string errorType);

	[LocalizedLoggerMessage(18305, LogLevel.Warning, "Reconnecting gave up after {Attempts} attempts.")]
	public static partial void ReconnectGaveUp(ILogger? logger, int attempts);

	[LocalizedLoggerMessage(18306, LogLevel.Warning, "Reconnecting stopped, because it failed with {ErrorType}.")]
	public static partial void ReconnectFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18307, LogLevel.Error, "The audit recorder failed, so what it was told of is refused. Error type: {ErrorType}.")]
	public static partial void AuditRecorderFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18308, LogLevel.Error, "The command redactor failed, so nothing of the command line is stored. Error type: {ErrorType}.")]
	public static partial void CommandRedactorFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18309, LogLevel.Warning, "A kept connection is ended, because its host key is revoked or rejected by now.")]
	public static partial void KeptKeyRefused(ILogger? logger);

	[LocalizedLoggerMessage(18310, LogLevel.Warning, "A connection hook failed and takes no part in this connection. Error: {ErrorType}.")]
	public static partial void HookFailed(ILogger? logger, string errorType);
}
