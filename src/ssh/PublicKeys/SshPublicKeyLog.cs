// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The log records of the public key subsystem. They name no user, key or address.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static partial class SshPublicKeyLog
{
	[LocalizedLoggerMessage(17300, LogLevel.Warning, "A request of the public key subsystem failed: {Request}, {ErrorType}.")]
	public static partial void RequestFailed(ILogger? logger, string request, string errorType);

	[LocalizedLoggerMessage(17301, LogLevel.Warning, "The access policy of the public key subsystem failed, so the request is refused: {ErrorType}.")]
	public static partial void PolicyFailed(ILogger? logger, string errorType);
}
