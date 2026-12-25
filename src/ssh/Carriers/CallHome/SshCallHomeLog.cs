// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// The log messages of call home, with the event ids from 17800 on. Of a peer they carry its address only, and an error
/// is named by its type.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshCallHomeLog
{
	// A peer can bring these about as often as it likes, so they are not louder than this.
	[LocalizedLoggerMessage(17800, LogLevel.Debug, "A caller from {EndPoint} was refused by a limit.")]
	public static partial void Refused(ILogger? logger, string? endPoint);

	[LocalizedLoggerMessage(17801, LogLevel.Debug, "A caller from {EndPoint} was dropped before its key exchange completed: {ErrorType}.")]
	public static partial void Dropped(ILogger? logger, string? endPoint, string errorType);

	[LocalizedLoggerMessage(17802, LogLevel.Warning, "A caller from {EndPoint} got no connection: {ErrorType}.")]
	public static partial void Failed(ILogger? logger, string? endPoint, string errorType);

	[LocalizedLoggerMessage(17803, LogLevel.Warning, "Accepting a caller failed; the listener goes on. Error type: {ErrorType}.")]
	public static partial void AcceptFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17804, LogLevel.Error, "The carrier listener is closed, so no further caller is taken. Error type: {ErrorType}.")]
	public static partial void ListenerLost(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17805, LogLevel.Debug, "The client was not reached or did not authenticate: {ErrorType}.")]
	public static partial void CallFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17806, LogLevel.Debug, "The client was called and has authenticated.")]
	public static partial void Called(ILogger? logger);

	[LocalizedLoggerMessage(17807, LogLevel.Warning, "The client left {Count} keepalive intervals unanswered, so the connection is ended.")]
	public static partial void KeepaliveLost(ILogger? logger, int count);
}
