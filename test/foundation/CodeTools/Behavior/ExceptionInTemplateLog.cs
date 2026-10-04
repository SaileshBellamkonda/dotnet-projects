// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// Log methods whose message names a parameter that has another role (the exception, the level, the logger), once in the attribute and
/// once in the neutral text of <c>Neutral/Texts.resx</c>. GBLOG016 is suppressed on purpose: the tests pin that the parameter is
/// rendered in the message and keeps its role.
/// </summary>
/// <remarks>
/// The methods have a class of their own because the in-process tests that compile <c>ResxNeutralLog.cs</c> expect the generator to
/// say nothing, and a generator driver reports its diagnostics before any <c>#pragma</c> is applied.
/// </remarks>
#pragma warning disable GBLOG016
internal static partial class ExceptionInTemplateLog
{
	[LocalizedLoggerMessage(LogLevel.Error, "Failed with {Cause}.")]
	public static partial void WithMessage(ILogger logger, Exception cause);

	[LocalizedLoggerMessage(LogLevel.Error)]
	public static partial void WithNeutralText(ILogger logger, Exception cause);

	[LocalizedLoggerMessage("Logged at {Level}.")]
	public static partial void LevelInMessage(ILogger logger, LogLevel level);

	[LocalizedLoggerMessage(LogLevel.Information, "Logged by {Logger}.")]
	public static partial void LoggerInMessage(ILogger logger);
}
#pragma warning restore GBLOG016
