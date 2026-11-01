// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Turns the result of a check into an assertion.
/// </summary>
internal static class Violations
{
	/// <summary>Asserts that a check found no offender.</summary>
	/// <param name="what">What the check looks for, for the message.</param>
	/// <param name="violations">The messages of the check.</param>
	internal static void AssertNone(string what, string[] violations)
	{
		ArgumentNullException.ThrowIfNull(violations);

		Assert.True(violations.Length == 0, what + ": " + string.Join("; ", violations));
	}
}
