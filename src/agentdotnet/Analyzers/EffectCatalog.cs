// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Maps what a member use does, as the shared detection sources recognise it, to the kinds of effect.
/// </summary>
internal static class EffectCatalog
{
	/// <summary>
	/// Says which effects a member use has.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns>The effects, or <see cref="DeclaredEffects.None"/> when the use has none that is catalogued.</returns>
	public static DeclaredEffects EffectsOf(MemberUse use)
	{
		DeclaredEffects effects = DeclaredEffects.None;

		if (ClockUses.Matches(use))
		{
			effects |= DeclaredEffects.Clock;
		}

		if (RandomnessUses.MakesAnIdentifier(use) || RandomnessUses.DrawsARandomValue(use))
		{
			effects |= DeclaredEffects.Randomness;
		}

		return effects;
	}
}
