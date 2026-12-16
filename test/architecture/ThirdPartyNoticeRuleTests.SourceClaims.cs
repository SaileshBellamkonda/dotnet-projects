// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ThirdPartyNoticeRuleTests
{
	/// <summary>
	/// Control: a line that names the product without one of the phrases is fine, because it states no provenance.
	/// </summary>
	[Fact]
	public void FindSourceViolations_LineNamingTheProductWithoutAPhrase_IsAccepted()
	{
		// Arrange
		List<string> headings = ["Alpha"];
		List<(string Path, string Text)> sources = [("src/Example.cs", "// Uses the napalm conventions for the prompt.\n// A textfsm style template is parsed here.")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: a product that comes before the phrase on the line is fine, because the phrase must be followed by the product.
	/// </summary>
	[Fact]
	public void FindSourceViolations_ProductBeforeThePhrase_IsAccepted()
	{
		// Arrange
		List<string> headings = ["Alpha"];
		List<(string Path, string Text)> sources = [("src/Example.cs", "// napalm is one of the sources; the loop is ported from elsewhere.")];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(headings, sources);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: the rule scans the six folders and the text file types that the notice policy names, so a dropped folder or type
	/// turns the suite red.
	/// </summary>
	[Fact]
	public void ScannedFoldersAndExtensions_NameTheSixFoldersAndTheTextFileTypes()
	{
		// Arrange
		// Act
		List<string> folders = [.. ThirdPartyNoticeRules.ScannedFolders];
		List<string> extensions = [.. ThirdPartyNoticeRules.ScannedExtensions];

		// Assert
		Assert.Equal(["src", "test", "docs", "samples", "scripts", "build"], folders);
		Assert.Equal([".cs", ".md", ".ps1", ".psm1", ".csproj", ".props", ".targets", ".yml", ".yaml", ".json", ".sql", ".pgsql", ".xml"], extensions);
	}

	/// <summary>
	/// Control: every phrase of the list is recognised, and the list holds the phrases and products the notice policy names, so
	/// a phrase or a product that is dropped from the list turns the suite red.
	/// </summary>
	[Fact]
	public void ProvenancePhrasesAndProducts_NameEveryPhraseAndProductOfThePolicy()
	{
		// Arrange
		List<(string Path, string Text)> sources = [.. ThirdPartyNoticeRules.ProvenancePhrases.Select(static (phrase, index) => ($"src/phrase{index}.cs", $"{phrase} napalm"))];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations([], sources);
		List<string> phrases = [.. ThirdPartyNoticeRules.ProvenancePhrases];
		List<string> products = [.. ThirdPartyNoticeRules.ProvenanceProducts];

		// Assert
		Assert.Equal(["ported from", "translated from", "derived from", "reimplemented from", "informed by", "based on", "adapted from", "inspired by", "ported", "derived"], phrases);
		Assert.Equal(["textfsm", "oxidized", "netconan", "napalm"], products);
		Assert.Equal(phrases.Count, violations.Count);
	}

	/// <summary>
	/// Control: each product is reported when no heading names it, and accepted when a heading contains its name in any case.
	/// </summary>
	/// <param name="product">The product name.</param>
	[Theory]
	[InlineData("textfsm")]
	[InlineData("oxidized")]
	[InlineData("netconan")]
	[InlineData("napalm")]
	public void FindSourceViolations_EachProduct_IsReportedWithoutAHeadingAndAcceptedWithOne(string product)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(product);
		List<(string Path, string Text)> sources = [("src/Example.cs", $"Ported from {product.ToUpperInvariant()}.")];

		// Act
		List<string> withoutHeading = ThirdPartyNoticeRules.FindSourceViolations(["Alpha", "Beta"], sources);
		List<string> withHeading = ThirdPartyNoticeRules.FindSourceViolations(["Alpha", $"Notice for {char.ToUpperInvariant(product[0])}{product[1..]} (version 1)"], sources);

		// Assert
		Assert.Equal([$"src/Example.cs:1: Ported from {product.ToUpperInvariant()}."], withoutHeading);
		Assert.Empty(withHeading);
	}

	/// <summary>
	/// Control: a word that merely ends in a phrase (<c>imported</c>, <c>exported</c>, <c>transported</c>, <c>supported</c>,
	/// <c>deported</c>, <c>reported</c>) or contains one is not a claim of provenance, even when an uncovered product follows.
	/// </summary>
	/// <param name="text">A line that names a product but no origin.</param>
	[Theory]
	[InlineData("// imported from napalm")]
	[InlineData("// exported from napalm")]
	[InlineData("// transported from napalm")]
	[InlineData("// supported from napalm")]
	[InlineData("// deported from napalm")]
	[InlineData("// reported from napalm")]
	[InlineData("// supported by napalm")]
	[InlineData("// imported napalm")]
	[InlineData("// exported napalm settings")]
	[InlineData("// the unsupported napalm path")]
	[InlineData("// Transported napalm frames")]
	[InlineData("// DerivedTypes use napalm")]
	[InlineData("// the derived_value of napalm")]
	[InlineData("// Imported settings are supported by netconan and NAPALM")]
	public void FindSourceViolations_WordThatContainsAPhrase_IsNotAClaim(string text)
	{
		// Arrange
		List<(string Path, string Text)> sources = [("src/Example.cs", text)];

		// Act
		List<string> violations = ThirdPartyNoticeRules.FindSourceViolations(["Alpha"], sources);

		// Assert
		Assert.Empty(violations);
	}
}
