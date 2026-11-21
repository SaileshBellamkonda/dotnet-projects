// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Holds the templates that ship in the packs of the vendors to the golden dump that the engine tests commit. The engine tests render every template from the files of the vendor folders and compare the full dump (fields, states, rules, diagnostics);
/// the engine keeps its compiled rules internal, so here the templates are reached the way a consumer reaches them, through the embedded catalogs (the pack of each vendor that ships templates) and the provider of a container, and held to what the public surface shows: the same
/// set of templates, and for each the same result and counts. A template added to or removed from a vendor folder, or changed so that its result or its counts change, without the golden files following fails here as well as there; a change that keeps them (a pattern, an option, an action) is caught only by the full comparison in the engine tests.
/// </summary>
/// <param name="conformance">The provider over the packs of the vendors, shared by the cases of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundledGoldenSummaryTests(ConformanceParser conformance) : IClassFixture<ConformanceParser>
{
	private const int MAX_LISTED = 5;

	private static string[] CatalogTemplateNames()
	{
		return
		[
			.. VendorPackSources.OfDefaultTemplates()
				.SelectMany(static source => CatalogTemplateNames(source))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
	}

	private static IEnumerable<string> CatalogTemplateNames(ITemplateSource source)
	{
		using StreamReader reader = new(source.Open(TemplateFileNames.CATALOG), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
		CatalogParseResult parsed = TemplateCatalog.Parse(reader.ReadToEnd());
		Assert.True(parsed.Succeeded && parsed.Catalog is not null, "The catalog of a vendor pack does not parse: " + string.Join("; ", parsed.Diagnostics));

		return [.. parsed.Catalog.Entries.SelectMany(static entry => entry.TemplateNames)];
	}

	/// <summary>The embedded catalogs of the vendor packs name exactly the templates that the golden files have a section for, so no template of a vendor pack escapes the golden dump and the dump holds none that they lack.</summary>
	[Fact]
	public void Catalogs_OfTheVendorPacks_NameExactlyTheTemplatesOfTheGoldenFile()
	{
		// Arrange
		string[] golden = [.. BundledGolden.Read().Select(static summary => summary.Name).Order(StringComparer.Ordinal)];

		// Act
		string[] catalogued = CatalogTemplateNames();

		// Assert
		string[] missingFromGolden = [.. catalogued.Except(golden, StringComparer.Ordinal)];
		string[] missingFromBundle = [.. golden.Except(catalogued, StringComparer.Ordinal)];
		Assert.True(missingFromGolden.Length == 0, "Templates of the vendor packs without a section in the golden files: " + string.Join(", ", missingFromGolden.Take(MAX_LISTED)));
		Assert.True(missingFromBundle.Length == 0, "Sections of the golden files for templates the vendor packs do not name: " + string.Join(", ", missingFromBundle.Take(MAX_LISTED)));
		Assert.NotEmpty(golden);
	}

	/// <summary>Every template of the golden files, read through the provider of the container, gives the same result and the same counts of fields, states, rules, backtracking rules and diagnostics as the golden files record.</summary>
	[Fact]
	public void GetTemplate_EveryTemplateOfTheGoldenFile_ReadsWithTheRecordedResultAndCounts()
	{
		// Arrange
		IReadOnlyList<GoldenTemplateSummary> golden = BundledGolden.Read();

		// Act
		List<string> differences = [];
		foreach (GoldenTemplateSummary expected in golden)
		{
			GoldenTemplateSummary actual = GoldenTemplateSummary.Of(expected.Name, conformance.Provider.GetTemplate(expected.Name));
			if (actual != expected)
			{
				differences.Add(expected.Name + ": the golden files say '" + expected.Describe() + "' but the provider gives '" + actual.Describe() + "'");
			}
		}

		// Assert
		Assert.True(differences.Count == 0, string.Join("\n", differences.Take(MAX_LISTED)) + (differences.Count > MAX_LISTED ? "\n... (" + differences.Count.ToString(CultureInfo.InvariantCulture) + " in all)" : string.Empty));
	}

	/// <summary>The summaries the reader takes from the golden files are not vacuous: every template read, each has fields, states and rules, and some have diagnostics and backtracking rules, so a reader that found no number would fail here and not pass by agreeing on zeros.</summary>
	[Fact]
	public void Read_GoldenFile_TakesRealCountsFromEverySection()
	{
		// Arrange & Act
		IReadOnlyList<GoldenTemplateSummary> golden = BundledGolden.Read();

		// Assert
		Assert.All(golden, static summary => Assert.True(summary.Succeeded, summary.Name + " did not read."));
		Assert.All(golden, static summary => Assert.True(summary.Fields > 0 && summary.States > 0 && summary.Rules > 0, summary.Name + " has no fields, states or rules."));
		Assert.Contains(golden, static summary => summary.Diagnostics > 0);
		Assert.Contains(golden, static summary => summary.BacktrackingRules > 0);
	}
}
