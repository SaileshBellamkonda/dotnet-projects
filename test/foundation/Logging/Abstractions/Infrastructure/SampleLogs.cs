// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// A well-formed log class: explicit ids inside the ranges of <see cref="SampleLogs.Ranges"/> and unique names, one method for
/// each attribute kind.
/// </summary>
internal static partial class ValidSampleLog
{
	[LoggerMessage(1000, LogLevel.Information, "Started.", EventName = "ValidStarted")]
	public static partial void Started(ILogger logger);

	[LocalizedLoggerMessage(1001, LogLevel.Warning, "Stopped {Name}.", EventName = "ValidStopped")]
	public static partial void Stopped(ILogger logger, string name);
}

/// <summary>
/// A log class whose two methods, one of each attribute kind, have no explicit event id.
/// </summary>
internal static partial class MissingIdSampleLog
{
	[LoggerMessage(LogLevel.Information, "No id.", EventName = "MissingIdStandard")]
	public static partial void Standard(ILogger logger);

	[LocalizedLoggerMessage(LogLevel.Information, "No id either.", EventName = "MissingIdLocalized")]
	public static partial void Localized(ILogger logger);
}

/// <summary>
/// The first of two log classes that use event id 1020.
/// </summary>
internal static partial class DuplicateIdFirstSampleLog
{
	[LoggerMessage(1020, LogLevel.Information, "First.", EventName = "DuplicateIdFirst")]
	public static partial void Method(ILogger logger);
}

/// <summary>
/// The second of two log classes that use event id 1020; it declares its method with the localized attribute.
/// </summary>
internal static partial class DuplicateIdSecondSampleLog
{
	[LocalizedLoggerMessage(1020, LogLevel.Information, "Second.", EventName = "DuplicateIdSecond")]
	public static partial void Method(ILogger logger);
}

/// <summary>
/// A log class whose only method uses an event id that no range of <see cref="SampleLogs.Ranges"/> contains.
/// </summary>
internal static partial class OutsideRangeSampleLog
{
	[LoggerMessage(2000, LogLevel.Information, "Outside.", EventName = "OutsideRange")]
	public static partial void Method(ILogger logger);
}

/// <summary>
/// A log class with an explicit, in-range id and no event name.
/// </summary>
internal static partial class MissingNameSampleLog
{
	[LoggerMessage(1030, LogLevel.Information, "Nameless.")]
	public static partial void Method(ILogger logger);
}

/// <summary>
/// The first of two log classes that use the event name <c>SharedName</c>.
/// </summary>
internal static partial class DuplicateNameFirstSampleLog
{
	[LocalizedLoggerMessage(1040, LogLevel.Information, "First.", EventName = "SharedName")]
	public static partial void Method(ILogger logger);
}

/// <summary>
/// The second of two log classes that use the event name <c>SharedName</c>.
/// </summary>
internal static partial class DuplicateNameSecondSampleLog
{
	[LoggerMessage(1041, LogLevel.Information, "Second.", EventName = "SharedName")]
	public static partial void Method(ILogger logger);
}

/// <summary>
/// A log class whose methods are not public and use ids outside every range, so only a validator that looks at non-public
/// methods reports them.
/// </summary>
internal static partial class NonPublicSampleLog
{
	[LoggerMessage(3000, LogLevel.Information, "Private.", EventName = "NonPublicPrivate")]
	private static partial void Hidden(ILogger logger);

	[LocalizedLoggerMessage(3001, LogLevel.Information, "Internal.", EventName = "NonPublicInternal")]
	internal static partial void Internal(ILogger logger);

	/// <summary>
	/// Calls the private method so the compiler sees it used.
	/// </summary>
	/// <param name="logger">The logger.</param>
	public static void LogHidden(ILogger logger) => Hidden(logger);
}

/// <summary>
/// A type with methods but no log methods.
/// </summary>
internal static class NoLogMethodsSample
{
	/// <summary>
	/// A method that carries no logging attribute.
	/// </summary>
	/// <returns>A constant.</returns>
	public static int Value() => 1;
}

/// <summary>
/// The range lists and type lists the validator tests share.
/// </summary>
internal static class SampleLogs
{
	/// <summary>
	/// Gets two sorted blocks, 1000-1099 and 1100-1199.
	/// </summary>
	public static IReadOnlyList<LogEventRange> Ranges { get; } =
	[
		new LogEventRange("Alpha", 1000, 1099),
		new LogEventRange("Beta", 1100, 1199)
	];
}
