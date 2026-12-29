// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// The log messages of the connection protocol, with the event ids from 18100 on. They carry the name of a limit or the
/// failure of a handler, and never themselves anything the peer sent.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshConnectionLog
{
	[LocalizedLoggerMessage(18100, LogLevel.Warning, "The connection ends. {Cause}")]
	public static partial void LimitExceeded(ILogger? logger, string cause);

	// A peer can bring this about as often as it likes, so it is not louder than this.
	[LocalizedLoggerMessage(18101, LogLevel.Debug, "Something the peer asked for was refused at the limit {Limit}.")]
	public static partial void LimitRefused(ILogger? logger, string limit);

	[LocalizedLoggerMessage(18102, LogLevel.Warning, "A request handler failed after its request was answered. Error type: {ErrorType}.")]
	public static partial void ReplyHandlerFailed(ILogger? logger, string errorType);
}
