// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Audit;

/// <summary>The log messages of the audit trail, with the event ids from 17600 on. They hold no part of an event.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshAuditTrailLog
{
	[LocalizedLoggerMessage(17600, LogLevel.Error, "An audit sink failed. Sink: {Sink}. Error type: {ErrorType}.")]
	public static partial void SinkFailed(ILogger? logger, string sink, string errorType);

	[LocalizedLoggerMessage(17601, LogLevel.Warning, "An audit sink is {Capacity} events behind, and events are lost.")]
	public static partial void SinkBehind(ILogger? logger, int capacity);

	[LocalizedLoggerMessage(17603, LogLevel.Warning, "The audit trail stopped with {Count} events lost, summed over its sinks.")]
	public static partial void StoppedWithLoss(ILogger? logger, long count);
}
