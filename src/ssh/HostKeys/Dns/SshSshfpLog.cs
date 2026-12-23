// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>Why DNS gave no result or refused a key. No record holds a host name or a key.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshSshfpLog
{
	[LocalizedLoggerMessage(17400, LogLevel.Warning, "An SSHFP lookup failed: {ErrorType}.")]
	public static partial void LookupFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17401, LogLevel.Warning, "An SSHFP answer is not DNSSEC validated over a secure transport, so it is not used.")]
	public static partial void Unvalidated(ILogger? logger);

	[LocalizedLoggerMessage(17402, LogLevel.Warning, "An SSHFP answer holds more than {Maximum} records, so it is not used.")]
	public static partial void TooManyRecords(ILogger? logger, int maximum);

	[LocalizedLoggerMessage(17403, LogLevel.Warning, "A host key does not match the SSHFP records of its name.")]
	public static partial void Mismatch(ILogger? logger);
}
