// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Maps what an operation does, as the shared detection sources recognise it, to the kinds of effect.
/// </summary>
internal static class EffectCatalog
{
	/// <summary>
	/// Finds the effects of an operation. What a member does wins over its being static state.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <param name="containingSymbol">The member the operation is declared in.</param>
	/// <param name="compilation">The compilation being analyzed.</param>
	/// <returns>The effects and the name a message calls the use by, or <see langword="null"/> when the operation has no catalogued effect.</returns>
	public static (DeclaredEffects Effects, string Subject)? Match(IOperation operation, ISymbol containingSymbol, Compilation compilation)
	{
		if (MemberUse.From(operation) is { } use && EffectsOf(use) is var effects && effects != DeclaredEffects.None)
		{
			return (effects, use.Subject);
		}

		return StaticState.Find(operation, containingSymbol, compilation) is { } state ? (DeclaredEffects.ExternalState, state) : null;
	}

	private static DeclaredEffects EffectsOf(MemberUse use)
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

		// Path.GetTempFileName creates the file it names; the shared file system types do not include Path.
		if (FileSystemUses.Matches(use) || (use.Name == "GetTempFileName" && use.IsOn("System.IO", "Path")))
		{
			effects |= DeclaredEffects.FileSystem;
		}

		if (NetworkUses.Matches(use))
		{
			effects |= DeclaredEffects.Network;
		}

		if (DatabaseUses.Matches(use))
		{
			effects |= DeclaredEffects.Database;
		}

		if (ProcessUses.Matches(use))
		{
			effects |= DeclaredEffects.Process;
		}

		// The tick count is a member of Environment that only reads the clock.
		return effects == DeclaredEffects.None && HostEnvironmentUses.Matches(use) ? DeclaredEffects.ExternalState : effects;
	}
}
