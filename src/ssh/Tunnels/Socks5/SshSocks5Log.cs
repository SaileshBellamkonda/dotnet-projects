// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// The log messages of the SOCKS5 endpoint, with the event ids from 18500 on. None carries a host, a port, a user, a
/// credential or anything that was forwarded; an error is named by its type.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshSocks5Log
{
	[LocalizedLoggerMessage(18500, LogLevel.Debug, "A SOCKS request is forwarded.")]
	public static partial void Forwarded(ILogger? logger);

	[LocalizedLoggerMessage(18501, LogLevel.Debug, "A SOCKS request was refused with reply {Reply}.")]
	public static partial void Refused(ILogger? logger, int reply);

	[LocalizedLoggerMessage(18502, LogLevel.Information, "A SOCKS client did not authenticate and was closed.")]
	public static partial void NotAuthenticated(ILogger? logger);

	[LocalizedLoggerMessage(18503, LogLevel.Debug, "A SOCKS client was closed: {ErrorType}.")]
	public static partial void Dropped(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(18504, LogLevel.Warning, "A SOCKS client was closed at once: {Limit} clients already wait to be served.")]
	public static partial void TooMany(ILogger? logger, int limit);

	[LocalizedLoggerMessage(18505, LogLevel.Warning, "The SOCKS endpoint stopped because its listener failed: {ErrorType}.")]
	public static partial void AcceptFailed(ILogger? logger, string errorType);
}
