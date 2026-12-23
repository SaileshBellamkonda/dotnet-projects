// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>What the TLS carriers log: never a certificate, a key, a host name or an address.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshTlsLog
{
	[LocalizedLoggerMessage(18800, LogLevel.Debug, "TLS is set up with {Protocol}.")]
	public static partial void Established(ILogger? logger, string protocol);

	[LocalizedLoggerMessage(18801, LogLevel.Warning, "TLS could not be set up: {ErrorType}.")]
	public static partial void HandshakeFailed(ILogger? logger, string errorType);
}
