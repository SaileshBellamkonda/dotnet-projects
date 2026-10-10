// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// A log method written with <see cref="LocalizedLoggerMessageAttribute"/>, so a test can read the attribute back through
/// reflection from a method the generators accept.
/// </summary>
internal static partial class AttributeSampleLog
{
	[LocalizedLoggerMessage(LogLevel.Warning, "Named {Value}.", EventId = 42, EventName = "NamedSample", SkipEnabledCheck = true, ResourceKey = "Samples.Named")]
	public static partial void Named(ILogger logger, int value);

	[LocalizedLoggerMessage(LogLevel.Information, "Plain sample.")]
	public static partial void Plain(ILogger logger);
}
