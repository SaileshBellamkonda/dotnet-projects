// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>The log messages of the proxy carriers. None holds a destination, a credential or what a proxy said.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshProxyLog
{
	[LocalizedLoggerMessage(18900, LogLevel.Debug, "The {Layer} proxy opened the tunnel.")]
	public static partial void TunnelOpened(ILogger? logger, string layer);

	[LocalizedLoggerMessage(18901, LogLevel.Debug, "The {Layer} proxy asked for authentication.")]
	public static partial void AuthenticationAsked(ILogger? logger, string layer);

	[LocalizedLoggerMessage(18902, LogLevel.Warning, "The {Layer} proxy did not open the tunnel: {ErrorType}.")]
	public static partial void ConnectFailed(ILogger? logger, string layer, string errorType);

	[LocalizedLoggerMessage(18903, LogLevel.Warning, "The {Layer} proxy is sent its credential over plain TCP, which is not encrypted.")]
	public static partial void CredentialInClear(ILogger? logger, string layer);
}
