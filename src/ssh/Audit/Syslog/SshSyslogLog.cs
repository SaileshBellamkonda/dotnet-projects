// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>The log messages of the syslog export, whose event ids are of the block of the audit library.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static partial class SshSyslogLog
{
	[LocalizedLoggerMessage(17602, LogLevel.Error, "The syslog collector cannot be reached. Error type: {ErrorType}.")]
	public static partial void CollectorUnreachable(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17604, LogLevel.Warning, "The syslog exporter stopped with {Count} events dropped.")]
	public static partial void StoppedWithLoss(ILogger? logger, long count);
}
