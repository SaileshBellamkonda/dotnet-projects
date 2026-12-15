// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers;

/// <summary>A built-in pattern as its use site evaluates it.</summary>
/// <param name="Name">The member the pattern was first found in.</param>
/// <param name="Pattern">The regular expression.</param>
/// <param name="Options">The options of the use site, with <see cref="RegexOptions.CultureInvariant"/> and without <see cref="RegexOptions.NonBacktracking"/>.</param>
internal sealed record PatternEntry(string Name, string Pattern, RegexOptions Options)
{
	/// <summary>Gets the key that identifies an expression: the pattern and its options.</summary>
	/// <value>The pair that two entries of the same expression share.</value>
	public (string Pattern, RegexOptions Options) Key => (Pattern, Options);
}
