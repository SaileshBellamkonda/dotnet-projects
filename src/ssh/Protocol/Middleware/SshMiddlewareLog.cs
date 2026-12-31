// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Protocol.Middleware;

/// <summary>
/// The log messages of the middleware pipeline, with the event ids 18160 to 18162.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static partial class SshMiddlewareLog
{
	[LocalizedLoggerMessage(18160, LogLevel.Warning, "The middleware {Middleware} failed before it passed the request on, so the request is refused. Error type: {ErrorType}.")]
	public static partial void FailedBeforeNext(ILogger? logger, string middleware, string errorType);

	[LocalizedLoggerMessage(18161, LogLevel.Warning, "The middleware {Middleware} failed after the request was passed on. Error type: {ErrorType}.")]
	public static partial void FailedAfterNext(ILogger? logger, string middleware, string errorType);

	[LocalizedLoggerMessage(18162, LogLevel.Warning, "The middleware {Middleware} did not finish within the time limit.")]
	public static partial void TimedOut(ILogger? logger, string middleware);
}
