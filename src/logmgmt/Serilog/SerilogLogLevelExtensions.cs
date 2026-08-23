// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Provides extension methods for converting between Serilog and Core logging level types.
/// </summary>
/// <remarks>
/// Bridges Serilog's <see cref="LogEventLevel"/> with the application's <see cref="LogEntryLevel"/> enumeration,
/// enabling consistent log level handling across different logging implementations.
/// </remarks>
internal static class SerilogLogLevelExtensions
{
	/// <summary>
	/// Converts a Serilog <see cref="LogEventLevel"/> to the corresponding <see cref="LogEntryLevel"/>.
	/// </summary>
	/// <param name="logLevel">The Serilog <see cref="LogEventLevel"/> to convert.</param>
	/// <returns>The equivalent <see cref="LogEntryLevel"/> value.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when an unknown <paramref name="logLevel"/> value is provided.</exception>
	/// <remarks>
	/// Maps Verbose→Trace, Debug→Debug, Information→Information, Warning→Warning, Error→Error, Fatal→Critical.
	/// </remarks>
	public static LogEntryLevel ToLogLevel(this LogEventLevel logLevel) => logLevel switch
	{
		LogEventLevel.Verbose => LogEntryLevel.Trace,
		LogEventLevel.Debug => LogEntryLevel.Debug,
		LogEventLevel.Information => LogEntryLevel.Information,
		LogEventLevel.Warning => LogEntryLevel.Warning,
		LogEventLevel.Error => LogEntryLevel.Error,
		LogEventLevel.Fatal => LogEntryLevel.Critical,
		_ => throw new ArgumentOutOfRangeException(nameof(logLevel), logLevel, null)
	};
}
