// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// The member uses whose result differs from call to call: new identifiers and random values.
/// </summary>
internal static class RandomnessUses
{
	/// <summary>
	/// Says whether a use makes a new identifier.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	public static bool MakesAnIdentifier(MemberUse use) => use.Name is "NewGuid" or "CreateVersion7" && use.IsOn("System", "Guid");

	/// <summary>
	/// Says whether a use draws a random value.
	/// </summary>
	/// <param name="use">The member use.</param>
	/// <returns><see langword="true"/> when it does.</returns>
	public static bool DrawsARandomValue(MemberUse use)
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
