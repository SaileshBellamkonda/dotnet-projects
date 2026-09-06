// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Sessions;

internal static partial class NetTillerLog
{
	[LoggerMessage(NetTillerLogEvents.Session.SESSION_PREPARED, LogLevel.Debug, "Device session prepared. DeviceType={DeviceType}, Driver={Driver}.", EventName = "SessionPrepared")]
	internal static partial void SessionPrepared(ILogger logger, string deviceType, string driver);

	[LoggerMessage(NetTillerLogEvents.Session.SESSION_POISONED, LogLevel.Debug, "The session is poisoned: the state of the shell is not known after a cancelled or failed operation. DeviceType={DeviceType}, Error={ExceptionType}.", EventName = "SessionPoisoned")]
	internal static partial void SessionPoisoned(ILogger logger, string deviceType, string exceptionType);

	[LoggerMessage(NetTillerLogEvents.Session.CLEANUP_SKIPPED, LogLevel.Debug, "The driver cleanup was skipped because the state of the shell is unknown after a cancelled or failed operation. DeviceType={DeviceType}.", EventName = "CleanupSkipped")]
	internal static partial void CleanupSkipped(ILogger logger, string deviceType);

	internal static void CleanupFailed(ILogger logger, Exception exception, string deviceType) => LogCleanupFailed(logger, deviceType, exception.GetType().Name);

	[LoggerMessage(NetTillerLogEvents.Session.CLEANUP_FAILED, LogLevel.Debug, "Driver cleanup failed during session disposal and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.", EventName = "CleanupFailed")]
	internal static partial void LogCleanupFailed(ILogger logger, string deviceType, string exceptionType);

	internal static void TransportCloseFailed(ILogger logger, Exception exception, string deviceType) => LogTransportCloseFailed(logger, deviceType, exception.GetType().Name);

	[LoggerMessage(NetTillerLogEvents.Session.TRANSPORT_CLOSE_FAILED, LogLevel.Debug, "Closing the transport failed during session disposal and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.", EventName = "TransportCloseFailed")]
	internal static partial void LogTransportCloseFailed(ILogger logger, string deviceType, string exceptionType);

	internal static void IgnoredFailure(ILogger logger, Exception exception, string deviceType) => LogIgnoredFailure(logger, deviceType, exception.GetType().Name);

	[LoggerMessage(NetTillerLogEvents.Session.IGNORED_FAILURE, LogLevel.Debug, "A best-effort operation failed and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.", EventName = "IgnoredFailure")]
	internal static partial void LogIgnoredFailure(ILogger logger, string deviceType, string exceptionType);

	[LoggerMessage(NetTillerLogEvents.Session.OPERATION_IGNORED_CLOSE, LogLevel.Warning, "A session was closed while an operation was still running, and the operation did not stop when it was cancelled, so the transport was aborted and the cleanup did not run: settings of the device that the cleanup restores may not have been restored. SessionId={SessionId}, DeviceType={DeviceType}.", EventName = "OperationIgnoredClose")]
	internal static partial void OperationIgnoredClose(ILogger logger, Guid sessionId, string deviceType);

	[LoggerMessage(NetTillerLogEvents.Configuration.CONFIG_ERROR_DETECTED, LogLevel.Debug, "The device rejected configuration command number {CommandNumber}. DeviceType={DeviceType}.", EventName = "ConfigErrorDetected")]
	internal static partial void ConfigErrorDetected(ILogger logger, string deviceType, int commandNumber);

	[LoggerMessage(NetTillerLogEvents.Configuration.CANDIDATE_NOT_CLEAN, LogLevel.Debug, "The candidate configuration already holds uncommitted changes, so the configuration send was refused before any line was written. DeviceType={DeviceType}.", EventName = "CandidateNotClean")]
	internal static partial void CandidateNotClean(ILogger logger, string deviceType);

	[LoggerMessage(NetTillerLogEvents.Configuration.CANDIDATE_DISCARDED, LogLevel.Debug, "Discarded the candidate configuration after a failed send. DeviceType={DeviceType}, Confirmed={Confirmed}.", EventName = "CandidateDiscarded")]
	internal static partial void CandidateDiscarded(ILogger logger, string deviceType, bool confirmed);

	internal static void CandidateDiscardFailed(ILogger logger, Exception exception, string deviceType) => LogCandidateDiscardFailed(logger, deviceType, exception.GetType().Name);

	[LoggerMessage(NetTillerLogEvents.Configuration.CANDIDATE_DISCARD_FAILED, LogLevel.Debug, "Discarding the candidate configuration after a failed send failed, so the state of the candidate is not known. DeviceType={DeviceType}, Error={ExceptionType}.", EventName = "CandidateDiscardFailed")]
	internal static partial void LogCandidateDiscardFailed(ILogger logger, string deviceType, string exceptionType);
}
