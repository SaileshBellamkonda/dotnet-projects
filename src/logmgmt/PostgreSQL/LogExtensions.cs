// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Provides Log Management-specific logging extension methods for structured logging of log-persistence operations.
/// </summary>
/// <remarks>
/// <para>
/// This class holds the source-generated logging methods for tracking errors that occur when writing log entries to the
/// backing store (e.g., database, gRPC endpoint).
/// </para>
/// <para>
/// All methods leverage <see cref="LoggerMessageAttribute"/> for compile-time code generation, providing
/// zero-allocation logging with minimal runtime overhead.
/// </para>
/// </remarks>
/// <seealso cref="LoggerMessageAttribute"/>
internal static partial class LogExtensions
{
	/// <summary>
	/// Logs an error that occurred while writing log entries to the database.
	/// </summary>
	/// <param name="logger">The logger instance used for recording the event.</param>
	/// <param name="exception">The exception that was raised during the write operation.</param>
	/// <remarks>
	/// <para>
	/// This method logs at <see cref="LogLevel.Error"/> level to capture persistence failures in the logging pipeline.
	/// Use this when a batched write to the log store (database, gRPC endpoint, or other sink) fails.
	/// </para>
	/// </remarks>
	[LoggerMessage(LogLevel.Error, "An error occurred while writing log entries to the database.")]
	public static partial void LogLogWriteError(this ILogger logger, Exception exception);
}
