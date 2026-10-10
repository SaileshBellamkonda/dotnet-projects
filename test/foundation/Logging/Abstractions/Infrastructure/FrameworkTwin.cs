// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// The twin of <see cref="LogExtensions.LogException(ILogger?, string, Exception)"/> written with the framework's
/// <see cref="LoggerMessageAttribute"/>, so a test can compare the event ids the two generators derive for the same method name.
/// </summary>
internal static partial class FrameworkTwin
{
	[LoggerMessage(LogLevel.Error, "x")]
	public static partial void LogException(ILogger logger);
}
