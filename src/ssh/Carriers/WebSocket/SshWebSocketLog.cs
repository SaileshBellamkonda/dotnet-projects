// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <summary>What the WebSocket carriers log: never a URL, a header, an origin or an address.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshWebSocketLog
{
	[LocalizedLoggerMessage(17900, LogLevel.Debug, "The WebSocket is open.")]
	public static partial void Opened(ILogger? logger);

	[LocalizedLoggerMessage(17901, LogLevel.Warning, "The WebSocket could not be opened: {ErrorType}.")]
	public static partial void ConnectFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17902, LogLevel.Warning, "A credential goes over ws, which is not encrypted, so it can be read on the way.")]
	public static partial void CredentialInClear(ILogger? logger);
}
