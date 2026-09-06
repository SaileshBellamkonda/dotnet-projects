// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Source-generated log messages of the session pool (event ids 6000 to 6099, see <see cref="NetTillerLogEvents"/>).
/// </summary>
/// <remarks>
/// <para>
/// This is one part of a partial class. Templates are fixed text and the arguments are bounded values: never a host, credentials, device output, or exception text. The pool is quiet by default: a session that is
/// closed is reported at Debug, because it is the pool doing what it is for. A sweep that fails is the exception: it means a defect, and it is reported at Warning.
/// </para>
/// </remarks>
internal static partial class NetTillerLog
{
	/// <summary>Logs that the session pool closed an idle session on its own.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	/// <param name="reason">Why the session was closed.</param>
	[LoggerMessage(NetTillerLogEvents.Pool.SESSION_EVICTED, LogLevel.Debug, "A pooled session was closed. DeviceType={DeviceType}, Reason={Reason}.", EventName = "PooledSessionEvicted")]
	internal static partial void PooledSessionEvicted(ILogger logger, string deviceType, SessionPoolEviction reason);

	/// <summary>Logs that the session pool closed a session that a call gave back, instead of keeping it.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	[LoggerMessage(NetTillerLogEvents.Pool.SESSION_DISCARDED, LogLevel.Debug, "A session that a call gave back was closed instead of pooled. DeviceType={DeviceType}.", EventName = "PooledSessionDiscarded")]
	internal static partial void PooledSessionDiscarded(ILogger logger, string deviceType);

	/// <summary>Logs that a sweep of the session pool failed.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exceptionType">The sanitized type name of the exception; its message is never logged.</param>
	[LoggerMessage(NetTillerLogEvents.Pool.SWEEP_FAILED, LogLevel.Warning, "A sweep of the session pool failed. ExceptionType={ExceptionType}.", EventName = "PooledSessionSweepFailed")]
	internal static partial void PooledSessionSweepFailed(ILogger logger, string exceptionType);
}
