// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// The log messages of TCP forwarding, with the event ids from 18400 on. None carries a host, a port, a user or anything
/// that was forwarded; an error is named by its type.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshTcpForwardingLog
{
	[LocalizedLoggerMessage(18400, LogLevel.Debug, "A connection was made to a forwarding target.")]
	public static partial void Connected(ILogger? logger);

	[LocalizedLoggerMessage(18401, LogLevel.Debug, "A forwarding target could not be connected: {ErrorType}.")]
	public static partial void ConnectFailed(ILogger? logger, string errorType);
}
