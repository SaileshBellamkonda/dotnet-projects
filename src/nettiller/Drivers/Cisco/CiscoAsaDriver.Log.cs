// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <content>The log message of the best-effort step that widens the console: the failure of a firewall that refuses the configuration mode is ignored, and written at the Debug level.</content>
internal sealed partial class CiscoAsaDriver
{
	/// <summary>Writes that a best-effort step failed and its failure was ignored; only the type of the exception is written.</summary>
	/// <param name="logger">The logger of the session.</param>
	/// <param name="exception">The failure that was ignored.</param>
	/// <param name="deviceType">The name of the platform.</param>
	/// <remarks>A fault of the logger is swallowed: writing the message must never change what the preparation does, so a firewall that refuses the configuration mode still opens the session.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A fault of the logger must not change what the preparation does: the session opens all the same.")]
	private static void IgnoredFailure(ILogger logger, Exception exception, string deviceType)
	{
		try
		{
			string exceptionType = exception.GetType().Name;
			LogIgnoredFailure(logger, deviceType, exceptionType);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Writes that a best-effort step failed and its failure was ignored.</summary>
	/// <param name="logger">The logger of the session.</param>
	/// <param name="deviceType">The name of the platform.</param>
	/// <param name="exceptionType">The type name of the exception; the text of the exception is never logged.</param>
	[LoggerMessage(EventId = CiscoLogBlock.IGNORED_FAILURE, EventName = "IgnoredFailure", Level = LogLevel.Debug, Message = "A best-effort operation failed and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.")]
	private static partial void LogIgnoredFailure(ILogger logger, string deviceType, string exceptionType);
}
