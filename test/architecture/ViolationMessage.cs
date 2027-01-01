// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Formats the collected rule violations into a single assertion message.
/// </summary>
/// <remarks>
/// Architecture rules fail in bulk: one bad edge usually drags several projects with it. Listing every offender in the
/// failure message turns a red test into a work list, instead of forcing a rerun after each individual fix.
/// </remarks>
internal static class ViolationMessage
{
	/// <summary>
	/// Renders a headline and one indented line per violation.
	/// </summary>
	/// <param name="headline">A short description of the rule that was broken.</param>
	/// <param name="violations">The offending items. An empty collection yields an empty message.</param>
	/// <returns>The formatted message, or an empty string when there are no violations.</returns>
	public static string Describe(string headline, IReadOnlyCollection<string> violations)
	{
		ArgumentNullException.ThrowIfNull(violations);

		return violations.Count == 0
			? string.Empty
			: $"{headline} ({violations.Count}):{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", violations)}";
	}

	/// <summary>Fails the test with the description of the violations, when there are any.</summary>
	/// <param name="headline">What the violations have in common.</param>
	/// <param name="violations">The violations.</param>
	public static void AssertNone(string headline, IReadOnlyCollection<string> violations)
	{
		string description = Describe(headline, violations);
		if (description.Length > 0)
		{
			Assert.Fail(description);
		}
	}
}
