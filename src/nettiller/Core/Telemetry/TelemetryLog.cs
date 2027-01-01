// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Source-generated log messages of the telemetry itself: the lifecycle of an operation (event ids 9000 to 9099) and the session transcript (9100 to 9199), see <see cref="NetTillerLogEvents"/>.
/// </summary>
/// <remarks>
/// <para>
/// Templates are fixed text and the arguments are bounded values: an operation name, the endpoint, a device type, an outcome, the fields of a <see cref="DeviceFailureDiagnostic"/>. No method takes an exception, so
/// no exception text can reach a logger through this class; use <see cref="DeviceExceptionSanitizer"/> to describe a failure first. An operation that failed is reported here at Debug only, because the failure is thrown to
/// the caller, which owns reporting it.
/// </para>
/// </remarks>
internal static partial class TelemetryLog
{
	/// <summary>Logs that an operation started.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="operation">The operation name (the span name without the product prefix, for example <c>command</c>).</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	[LoggerMessage(NetTillerLogEvents.Operation.STARTED, LogLevel.Debug, "Operation {Operation} on {Host}:{Port} started. DeviceType={DeviceType}.", EventName = "OperationStarted")]
	internal static partial void OperationStarted(ILogger logger, string operation, string host, int port, string deviceType);

	/// <summary>Logs that an operation completed.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="operation">The operation name.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	/// <param name="elapsedMs">How long the operation took, in milliseconds.</param>
	[LoggerMessage(NetTillerLogEvents.Operation.COMPLETED, LogLevel.Debug, "Operation {Operation} on {Host}:{Port} completed. DeviceType={DeviceType}, ElapsedMs={ElapsedMs}.", EventName = "OperationCompleted")]
	internal static partial void OperationCompleted(ILogger logger, string operation, string host, int port, string deviceType, double elapsedMs);

	/// <summary>Logs that an operation failed (the failure is thrown to the caller, which owns reporting it).</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="operation">The operation name.</param>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	/// <param name="outcome">The outcome (bounded, see <see cref="NetTillerTelemetryNames.Outcomes"/>).</param>
	/// <param name="failureKind">The category of the failure.</param>
	/// <param name="retriable">Whether repeating the operation can succeed.</param>
	/// <param name="stateImpact">What the failure did to the device.</param>
	/// <param name="exceptionType">The sanitized type name of the exception.</param>
	/// <param name="reason">The fixed message of the NetTiller failure, or empty; never text of the device (see <see cref="DeviceFailureDiagnostic.Message"/>).</param>
	/// <param name="elapsedMs">How long the operation took, in milliseconds.</param>
	[LoggerMessage(NetTillerLogEvents.Operation.FAILED, LogLevel.Debug, "Operation {Operation} on {Host}:{Port} failed. DeviceType={DeviceType}, Outcome={Outcome}, FailureKind={FailureKind}, Retriable={Retriable}, StateImpact={StateImpact}, ExceptionType={ExceptionType}, ElapsedMs={ElapsedMs}. {Reason}", EventName = "OperationFailed")]
	internal static partial void OperationFailed(ILogger logger, string operation, string host, int port, string deviceType, string outcome, NetTillerFailureKind failureKind, bool retriable, DeviceStateImpact stateImpact, string exceptionType, double elapsedMs, string reason);

	/// <summary>Logs, once at the end of a stream, that it dropped events because they were not read fast enough (the consumer reads the count on the stream, and owns reporting it).</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="operation">The name of the operation of the stream.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	/// <param name="droppedCount">How many events were dropped.</param>
	[LoggerMessage(NetTillerLogEvents.Operation.STREAM_EVENTS_DROPPED, LogLevel.Debug, "A stream dropped events because they were not read fast enough. Operation={Operation}, DeviceType={DeviceType}, DroppedCount={DroppedCount}.", EventName = "StreamEventsDropped")]
	internal static partial void StreamEventsDropped(ILogger logger, string operation, string deviceType, long droppedCount);

	/// <summary>Logs that the transcript of a session could not be written and was disabled for that session.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="sessionId">The identifier of the session.</param>
	/// <param name="cause">Where it failed.</param>
	/// <param name="exceptionType">The sanitized type name of the exception; its message is never logged.</param>
	[LoggerMessage(NetTillerLogEvents.Transcript.UNAVAILABLE, LogLevel.Warning, "The session transcript could not be written and is disabled for this session. SessionId={SessionId}, Cause={Cause}, ExceptionType={ExceptionType}.", EventName = "TranscriptUnavailable")]
	internal static partial void TranscriptUnavailable(ILogger logger, Guid sessionId, TranscriptFailureCause cause, string exceptionType);

	/// <summary>Logs that the transcript of a session reached its size limit and later entries are dropped.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="sessionId">The identifier of the session.</param>
	/// <param name="maxBytes">The most bytes the session can write in all.</param>
	/// <param name="segments">The most files the session can write.</param>
	[LoggerMessage(NetTillerLogEvents.Transcript.LIMIT_REACHED, LogLevel.Information, "The session transcript reached its size limit; later entries are dropped. SessionId={SessionId}, MaxBytes={MaxBytes}, Segments={Segments}.", EventName = "TranscriptLimitReached")]
	internal static partial void TranscriptLimitReached(ILogger logger, Guid sessionId, long maxBytes, int segments);

	/// <summary>Logs that a transcript file was created.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="sessionId">The identifier of the session.</param>
	/// <param name="segment">The one-based number of the file.</param>
	[LoggerMessage(NetTillerLogEvents.Transcript.FILE_CREATED, LogLevel.Debug, "A session transcript file was created. SessionId={SessionId}, Segment={Segment}.", EventName = "TranscriptFileCreated")]
	internal static partial void TranscriptFileCreated(ILogger logger, Guid sessionId, int segment);
}
