// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Conformance;

namespace GoldBull.TextExtract.Vectors;

/// <summary>
/// The vector E.FLIP-1 of Appendix E: a template of format version 1 means the same when its header is changed to <c>textextract 2</c> (section 2.8 of the TextExtract specification). Every
/// template of the converted bundle is read as it is and with the one header line changed; the dump of the second reading must be the committed golden dump
/// of the first. The templates are enumerated through the catalog of the bundle and the source its library reads with, never through a folder, and the curated
/// fixtures reach their templates through the same catalog.
/// </summary>
/// <remarks>
/// The comparison never goes through the update path of the golden files: a run with the variable that regenerates them set is not a check, and this class
/// reads the files without writing them.
/// </remarks>
/// <param name="bundle">The converted bundle.</param>
[Trait("Spec", "FormatVersion2")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FormatVersion2HeaderFlipTests(ConformanceBundle bundle) : IClassFixture<ConformanceBundle>
{
	private const string VERSION_1_HEADER = "textextract 1";
	private const string VERSION_2_HEADER = "textextract 2";

	private static BundledTemplate Flip(BundledTemplate template)
	{
		string[] lines = template.Text.Split('\n');
		int index = Array.IndexOf(lines, VERSION_1_HEADER);
		Assert.True(index >= 0, "The template '" + template.Name + "' has no header line '" + VERSION_1_HEADER + "'.");
		Assert.Equal(1, lines.Count(static line => line == VERSION_1_HEADER));
		lines[index] = VERSION_2_HEADER;
		return template with { Text = string.Join('\n', lines) };
	}

	/// <summary>Exactly one line of every template changes, and it is the header line.</summary>
	[Fact]
	public void Flip_EveryBundledTemplate_ChangesTheHeaderLineAndNothingElse()
	{
		// Arrange
		IReadOnlyList<BundledTemplate> templates = BundledTemplates.Enumerate(bundle);

		// Act
		BundledTemplate[] flipped = [.. templates.Select(Flip)];

		// Assert
		Assert.NotEmpty(templates);
		for (int index = 0; index < templates.Count; index++)
		{
			Assert.Equal(templates[index].Name, flipped[index].Name);
			string[] before = templates[index].Text.Split('\n');
			string[] after = flipped[index].Text.Split('\n');
			Assert.Equal(before.Length, after.Length);
			Assert.Single(before.Zip(after), static pair => pair.First != pair.Second);
		}
	}

	/// <summary>E.FLIP-1: the dump of every bundled template under the header of version 2 is the committed golden dump of the same template under the header of version 1.</summary>
	[Fact]
	public void Dump_EveryBundledTemplateWithHeaderOfVersion2_MatchesTheGoldenFiles()
	{
		// Arrange
		IReadOnlyList<BundledTemplate> flipped = [.. BundledTemplates.Enumerate(bundle).Select(Flip)];
		IReadOnlyDictionary<string, string> actual = BundleGolden.BuildFiles(flipped);
		IReadOnlyDictionary<string, string> expected = BundleGolden.ReadFiles();

		// Act
		string? difference = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotEmpty(expected);
		Assert.True(difference is null, difference);
	}

	/// <summary>E.FLIP-1: the templates that the curated fixtures reach, found through the catalog of the bundle, read to the same dump under both headers, diagnostics included.</summary>
	[Fact]
	public void Dump_CuratedFixtureTemplatesWithHeaderOfVersion2_EqualTheDumpUnderVersion1()
	{
		// Arrange
		SortedSet<string> names = new(StringComparer.Ordinal);
		foreach (ConformanceFixture fixture in FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory))
		{
			LibraryLookup? lookup = bundle.Find(fixture.Platform, fixture.Command);
			Assert.NotNull(lookup);
			names.UnionWith(lookup.Entry.TemplateNames);
		}

		BundledTemplate[] curated = [.. BundledTemplates.Enumerate(bundle).Where(template => names.Contains(template.Name))];

		// Act
		string[] different = [.. curated.Where(static template => TemplateDump.Render(template.Text) != TemplateDump.Render(Flip(template).Text)).Select(static template => template.Name)];

		// Assert
		Assert.NotEmpty(curated);
		Assert.True(different.Length == 0, "Templates that read differently under the header of version 2: " + string.Join(", ", different.Take(5)));
	}

	/// <summary>The extraction of a curated fixture by the template under the header of version 2 gives the records of the template under version 1.</summary>
	[Fact]
	public void Extract_CuratedFixtureWithHeaderOfVersion2_GivesTheSameRecordsAsVersion1()
	{
		// Arrange
		Func<string, string?> source = bundle.Source;
		List<string> different = [];
		int checkedFixtures = 0;
		foreach (ConformanceFixture fixture in FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory))
		{
			LibraryLookup? lookup = bundle.Find(fixture.Platform, fixture.Command);
			Assert.NotNull(lookup);
			Assert.True(lookup.Succeeded, "The library could not build the set of the fixture '" + fixture.Id + "'.");
			TextExtractTemplate[] flipped = [.. lookup.Entry.TemplateNames.Select(name => ParseFlipped(name, source))];
			TemplateSetResult created = TemplateSet.Create(fixture.Id, flipped, [.. lookup.Entry.TemplateNames]);
			Assert.True(created.Succeeded, "The set of the fixture '" + fixture.Id + "' was not created.");
			Assert.NotNull(created.Set);
			string text = Utf8Text.ReadAllText(fixture.RawPath);

			// Act
			ExtractResult version1 = lookup.Set.Extract(text, null, TestContext.Current.CancellationToken);
			ExtractResult version2 = created.Set.Extract(text, null, TestContext.Current.CancellationToken);

			// Assert
			checkedFixtures++;
			if (!version1.Succeeded || !version2.Succeeded || !version1.Records.SequenceEqual(version2.Records) || !version1.Diagnostics.SequenceEqual(version2.Diagnostics))
			{
				different.Add(fixture.Id);
			}
		}

		Assert.True(checkedFixtures > 0);
		Assert.True(different.Count == 0, "Fixtures whose result changed under the header of version 2: " + string.Join(", ", different.Take(5)));
	}

	private static TextExtractTemplate ParseFlipped(string name, Func<string, string?> source)
	{
		string text = source(name) ?? throw new InvalidDataException("The bundle has no file for the template '" + name + "'.");
		return TextExtractTemplate.ParseOrThrow(Flip(new BundledTemplate(name, text)).Text);
	}
}
