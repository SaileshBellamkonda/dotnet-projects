// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>The log messages of the endpoint. None holds a destination, a credential or a forwarded byte.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshHttpConnectLog
{
	[LocalizedLoggerMessage(18600, LogLevel.Debug, "An HTTP CONNECT request is forwarded.")]
	public static partial void Forwarded(ILogger? logger);

	[LocalizedLoggerMessage(18601, LogLevel.Debug, "An HTTP CONNECT request was refused with status {Status}.")]
	public static partial void Refused(ILogger? logger, int status);

	[LocalizedLoggerMessage(18602, LogLevel.Information, "An HTTP CONNECT client did not authenticate and was closed.")]
	public static partial void NotAuthenticated(ILogger? logger);

	[LocalizedLoggerMessage(18603, LogLevel.Debug, "An HTTP CONNECT client was closed: {ErrorType}.")]
	public static partial void Dropped(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18604, LogLevel.Warning, "An HTTP CONNECT client was closed at once: {Limit} clients already wait to be served.")]
	public static partial void TooMany(ILogger? logger, int limit);

	[LocalizedLoggerMessage(18605, LogLevel.Warning, "The HTTP CONNECT endpoint stopped because its listener failed: {ErrorType}.")]
	public static partial void AcceptFailed(ILogger? logger, string errorType);
}
