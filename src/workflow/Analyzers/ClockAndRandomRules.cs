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
		if (ClockUses.Matches(use))
		{
			return DiagnosticDescriptors.CurrentTime;
		}

		if (RandomnessUses.MakesAnIdentifier(use))
		{
			return DiagnosticDescriptors.NewIdentifier;
		}

		return RandomnessUses.DrawsARandomValue(use) ? DiagnosticDescriptors.RandomValue : null;
	}
}
