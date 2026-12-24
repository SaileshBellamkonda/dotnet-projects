// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the free text that describes the built-in volatile-line patterns and the built-in redaction rules: that it is plain text the code never parses, and that every description is one short line.
/// </summary>
/// <remarks>The evidence of a pattern says what the device prints and why it changes between two reads; the coverage of a rule says which secret it masks and where it sits. The code reads neither.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigDescriptionTextTests
{
	private const int MAX_LENGTH = 250;

	/// <summary>
	/// Verifies that the evidence of a pattern is free text: a pattern built with any non-empty text keeps that text as it is.
	/// </summary>
	/// <param name="evidence">The text.</param>
	[Theory]
	[InlineData("x")]
	[InlineData("The device prints the time of the read.")]
	[InlineData("two lines\nof text")]
	[InlineData("text with an expression-like tail: ^(a|b)+$ and a path /etc/hosts")]
	[InlineData("text in another script: äöü")]
	public void Evidence_IsFreeText(string evidence)
	{
		// Arrange
		Regex expression = new("^x$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500));

		// Act
		VolatileLinePattern pattern = new("test.pattern", ConfigFamily.All, expression, evidence);

		// Assert
		Assert.Equal(evidence, pattern.Evidence);
	}

	/// <summary>
	/// Verifies that the evidence of every built-in pattern is one short line: not empty, no line break, and at most two hundred and fifty characters.
	/// </summary>
	[Fact]
	public void BuiltInPatterns_EvidenceIsOneShortLine()
	{
		// Arrange
		IReadOnlyList<VolatileLinePattern> patterns = BuiltInConfigPatterns.All;

		// Act
		string[] offenders = [.. patterns.Where(static pattern => !IsOneShortLine(pattern.Evidence)).Select(static pattern => pattern.Id)];

		// Assert
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies that the coverage of every built-in redaction rule, the contextual rules included, is one short line: not empty, no line break, and at most two hundred and fifty characters.
	/// </summary>
	[Fact]
	public void BuiltInRules_CoverageIsOneShortLine()
	{
		// Arrange
		RedactionRule[] rules = [.. BuiltInRedactionRules.All, BuiltInRedactionRules.FortiOsSnmpCommunityName, BuiltInRedactionRules.IndentedKey, BuiltInRedactionRules.VyosTrapTargetCommunity, BuiltInRedactionRules.HsrpGroupAuthentication, BuiltInRedactionRules.JunosSnmpBareName];

		// Act
		string[] offenders = [.. rules.Where(static rule => !IsOneShortLine(rule.Coverage)).Select(static rule => rule.Id)];

		// Assert
		Assert.Empty(offenders);
	}

	private static bool IsOneShortLine(string text) =>
		!string.IsNullOrWhiteSpace(text) && text.Length <= MAX_LENGTH && text.AsSpan().IndexOfAny('\r', '\n') < 0;
}
