// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The rules about values a replay does not repeat: the clock, new identifiers and random numbers.
/// </summary>
internal static class ClockAndRandomRules
{
	/// <summary>
	/// Finds the rule a member use breaks.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns>The rule, or <see langword="null"/> when none applies.</returns>
	public static DiagnosticDescriptor? Match(MemberUse use)
	{
		if (ReadsTheClock(use))
		{
			return DiagnosticDescriptors.CurrentTime;
		}

		if (use.Name is "NewGuid" or "CreateVersion7" && use.IsOn("System", "Guid"))
		{
			return DiagnosticDescriptors.NewIdentifier;
		}

		return DrawsARandomValue(use) ? DiagnosticDescriptors.RandomValue : null;
	}

	private static bool ReadsTheClock(MemberUse use) => use.Name switch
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

	private static bool DrawsARandomValue(MemberUse use)
	{
		if (use.IsMethod && use.IsOnDerived("System", "Random"))
		{
			return true;
		}

		if (use.IsMethod && use.Name != "Dispose" && use.IsOnDerived("System.Security.Cryptography", "RandomNumberGenerator"))
		{
			return true;
		}

		if (use.Name == "Shuffle" && use.IsOn("System.Linq", "Enumerable"))
		{
			return true;
		}

		return use.Name is "GetRandomFileName" or "GetTempFileName" && use.IsOn("System.IO", "Path");
	}
}
