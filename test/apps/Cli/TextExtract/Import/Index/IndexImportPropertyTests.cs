// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;
using static GoldBull.Apps.Cli.TextExtract.Harness.DiagnosticFormat;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Property tests of the index importer over seeded generated indexes (section 3.5 of docs/dev/textextract/converter-spec.md): the conversion succeeds without a
/// diagnostic, the result is a catalog the engine's reader accepts, and every entry's template names, platform pattern and command
/// pattern survive; the hostname column leaves no trace. The text is independent of the line terminator and of the notice.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportPropertyTests
{
	/// <summary>The seeds of the generated indexes.</summary>
	public static TheoryData<int> Seeds
	{
		get
		{
			TheoryData<int> seeds = [];
			for (int seed = 1; seed <= 80; seed++)
			{
				seeds.Add(seed);
			}

			return seeds;
		}
	}

	/// <summary>A generated index converts to exactly the expected catalog, without any diagnostic.</summary>
	/// <param name="seed">The seed of the generator.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedIndex_SucceedsWithTheExpectedCatalog(int seed)
	{
		// Arrange
		GeneratedLegacyIndex generated = IndexImportGenerator.Generate(seed);
		string legacy = generated.Render("\n", finalTerminator: true);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, generated.ExpectedText);
	}

	/// <summary>The converted text is read by <see cref="TemplateCatalog.Parse(string, CatalogOptions?)"/> without a diagnostic, and every entry keeps its templates, platform pattern and command pattern.</summary>
	/// <param name="seed">The seed of the generator.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedIndex_EntriesSurviveInTheParsedCatalog(int seed)
	{
		// Arrange
		GeneratedLegacyIndex generated = IndexImportGenerator.Generate(seed);
		ImportResult result = ConvertIndex(generated.Render("\n", finalTerminator: true));
		Assert.True(result.Succeeded, Describe(result.Diagnostics));

		// Act
		CatalogParseResult parsed = TemplateCatalog.Parse(result.Text!);

		// Assert
		Assert.True(parsed.Succeeded, Describe(parsed.Diagnostics));
		Assert.Empty(parsed.Diagnostics);
		TemplateCatalog catalog = Assert.IsType<TemplateCatalog>(parsed.Catalog);
		Assert.Equal(generated.Entries.Count, catalog.Entries.Count);
		for (int i = 0; i < generated.Entries.Count; i++)
		{
			GeneratedIndexEntry expected = generated.Entries[i];
			CatalogEntry actual = catalog.Entries[i];
			Assert.Equal(i, actual.Position);
			Assert.Equal(expected.BodyLine + 3, actual.Line);
			Assert.Equal(expected.Names, actual.TemplateNames);
			Assert.Equal(expected.PlatformPattern, actual.PlatformPattern);
			Assert.Equal(expected.CommandPattern, actual.CommandPattern);
		}
	}

	/// <summary>Every entry matches the platform and the commands it was generated for: the platform as a whole, the command from its start, typed in full or as short as the completion allows.</summary>
	/// <param name="seed">The seed of the generator.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedIndex_EntriesMatchTheirPlatformAndCommands(int seed)
	{
		// Arrange
		GeneratedLegacyIndex generated = IndexImportGenerator.Generate(seed);
		ImportResult result = ConvertIndex(generated.Render("\n", finalTerminator: true));
		TemplateCatalog catalog = TemplateCatalog.Parse(result.Text!).Catalog!;

		// Act & Assert
		for (int i = 0; i < generated.Entries.Count; i++)
		{
			GeneratedIndexEntry expected = generated.Entries[i];
			CatalogEntry actual = catalog.Entries[i];
			Assert.True(actual.IsMatch(expected.PlatformSample, expected.FullCommand), "Entry " + i.ToString(CultureInfo.InvariantCulture) + " does not match its full command '" + expected.FullCommand + "'.");
			Assert.True(actual.IsMatch(expected.PlatformSample, expected.MinimalCommand), "Entry " + i.ToString(CultureInfo.InvariantCulture) + " does not match its minimal command '" + expected.MinimalCommand + "'.");
			Assert.False(actual.IsMatch("nothing-here", expected.FullCommand), "Entry " + i.ToString(CultureInfo.InvariantCulture) + " matches an unrelated platform.");
		}
	}

	/// <summary>The line terminator, a final terminator and a byte-order mark make no difference to the converted text.</summary>
	/// <param name="seed">The seed of the generator.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedIndex_TextIsTheSameForEveryLineTerminator(int seed)
	{
		// Arrange
		GeneratedLegacyIndex generated = IndexImportGenerator.Generate(seed);
		string[] terminators = ["\n", "\r\n", "\r"];

		foreach (string terminator in terminators)
		{
			foreach (bool finalTerminator in (bool[])[true, false])
			{
				// Act
				ImportResult result = ConvertIndex(generated.Render(terminator, finalTerminator));

				// Assert
				AssertConverted(result, generated.ExpectedText);
			}
		}
	}

	/// <summary>With the notice the text is the catalog notice, a blank line and the text without it; the entries move down by five lines.</summary>
	/// <param name="seed">The seed of the generator.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedIndex_WithTheNoticeIsTheNoticeAndTheTextWithoutIt(int seed)
	{
		// Arrange
		GeneratedLegacyIndex generated = IndexImportGenerator.Generate(seed);
		string legacy = generated.Render("\n", finalTerminator: true);
		string notice = "# Converted from ntc_templates/templates/index of the ntc-templates project, release v9.3.0.\n"
			+ "# Changed: converted to the TextExtract catalog syntax; otherwise unmodified.\n"
			+ "# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.\n"
			+ "# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.\n";

		// Act
		ImportResult result = ConvertIndex(legacy, Options(includeNotice: true));

		// Assert
		AssertConverted(result, notice + "\n" + generated.ExpectedText);
		TemplateCatalog catalog = TemplateCatalog.Parse(result.Text!).Catalog!;
		Assert.Equal(generated.Entries.Select(static entry => entry.BodyLine + 8), catalog.Entries.Select(static entry => entry.Line));
	}

	/// <summary>Converting a generated index twice gives byte-identical text.</summary>
	/// <param name="seed">The seed of the generator.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedIndex_IsDeterministic(int seed)
	{
		// Arrange
		string legacy = IndexImportGenerator.Generate(seed).Render("\r\n", finalTerminator: false);

		// Act
		ImportResult first = ConvertIndex(legacy, Options(includeNotice: true));
		ImportResult second = ConvertIndex(legacy, Options(includeNotice: true));

		// Assert
		Assert.Equal(first.Text, second.Text);
		Assert.Equal(Render(first.Diagnostics), Render(second.Diagnostics));
	}

	/// <summary>The generator itself is reproducible: one seed gives one index, and different seeds give different ones.</summary>
	[Fact]
	public void Generate_SameSeed_GivesTheSameIndex()
	{
		// Act
		string one = IndexImportGenerator.Generate(7).Render("\n", true);
		string again = IndexImportGenerator.Generate(7).Render("\n", true);
		int distinct = Enumerable.Range(1, 80).Select(static seed => IndexImportGenerator.Generate(seed).Render("\n", true)).Distinct(StringComparer.Ordinal).Count();

		// Assert
		Assert.Equal(one, again);
		Assert.True(distinct > 60, "The generator should produce mostly distinct indexes, but made " + distinct.ToString(CultureInfo.InvariantCulture));
	}
}
