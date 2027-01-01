// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// The member uses that read the clock.
/// </summary>
internal static class ClockUses
{
	/// <summary>
	/// Says whether a use reads the clock.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	public static bool Matches(MemberUse use) => use.Name switch
	{
		"Now" or "UtcNow" or "Today" => use.IsOn("System", "DateTime") || use.IsOn("System", "DateTimeOffset"),
		"TickCount" or "TickCount64" => use.IsOn("System", "Environment"),
		"GetUtcNow" or "GetLocalNow" => use.IsOnDerived("System", "TimeProvider"),
		"GetTimestamp" => use.IsOnDerived("System", "TimeProvider") || IsStopwatch(use),

		// The overload with two timestamps computes and reads nothing.
		"GetElapsedTime" => use.ParameterCount == 1 && (use.IsOnDerived("System", "TimeProvider") || IsStopwatch(use)),
		WellKnownMemberNames.InstanceConstructorName or "StartNew" or "Start" or "Restart" or "Elapsed" or "ElapsedMilliseconds" or "ElapsedTicks" => IsStopwatch(use),
		_ => false,
	};

	private static bool IsStopwatch(MemberUse use) => use.IsOn("System.Diagnostics", "Stopwatch");
}
