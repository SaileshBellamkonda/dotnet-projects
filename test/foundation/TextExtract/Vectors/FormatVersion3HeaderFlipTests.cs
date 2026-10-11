// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.TextExtract.Conformance;
using GoldBull.TextExtract.Reading;
using GoldBull.TextExtract.Shared;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Vectors;

/// <summary>
/// A template of format version 1 or 2 means the same when its header is changed to <c>textextract 3</c>: the same fields, states,
/// rules, reading diagnostics and records. Every template that is valid under its own header is checked: the templates of the vendor
/// folders, the templates of the reading vectors, the shared templates of the sets and a typed template of version 2. The typed
/// forms of the cells may differ only for the spellings that version 3 adds.
/// </summary>
/// <remarks>
/// The comparison never goes through the update path of the golden files: a run with the variable that regenerates them set is not a
/// check, and this class reads the files without writing them. The dump renders neither the type nor the default of a field and no
/// message of a diagnostic, so those are compared beside it.
/// </remarks>
/// <param name="bundle">The converted bundle.</param>
[Trait("Spec", "FormatVersion3")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed partial class FormatVersion3HeaderFlipTests(ConformanceBundle bundle) : IClassFixture<ConformanceBundle>
{
	/// <summary>The options that act while the template runs (carry, back-fill, lists, required and the end of input) act the same under version 3.</summary>
	[Fact]
	public void Extract_RunTimeOptionsWithHeaderOfVersion3_GiveTheSameRecords()
	{
		// Arrange
		string template = Fence(
			"""
			textextract 2

			field HOST `\S+` backfill
			field SITE `\S+` carry
			field PORT `\d+` required
			field TAGS `\S+` collect

			state Start
				match `site {{SITE}}$`
				match `port {{PORT}}$`
				match `tag {{TAGS}}$`
				match `next$` then emit
				match `host {{HOST}}$`
			""");
		const string INPUT = "site lab\nport 1\ntag a\ntag b\nnext\nhost core1\ntag lost\nnext\nport 2\n";

		// Act
		ExtractResult older = Compile(template).Extract(INPUT);
		ExtractResult newer = Compile(Flip(template)).Extract(INPUT);

		// Assert
		Assert.Equal(older.Records, newer.Records);
		Assert.Equal(older.Statistics, newer.Statistics);
		Assert.Equal(older.Diagnostics, newer.Diagnostics);
		Assert.Equal(2, newer.Records.Count);
		Assert.Equal("core1", newer.Records[0]["HOST"].Text);
		Assert.Equal(["a", "b"], newer.Records[0]["TAGS"].Items);
		Assert.Equal("lab", newer.Records[1]["SITE"].Text);
	}

	private const string TYPED_TEMPLATE =
		"""
		textextract 2

		field KEY      `\S+`       key
		field NAME     `\S+`
		field COUNT    `\S+`       as int
		field SIZE     `\S+`       as uint
		field UP       `\S+`       as bool
		field ADDRESS  `\S+`       as ipv4
		field SIXTH    `\S+`       as ipv6
		field HARDWARE `\S+`       as mac
		field AGE      `.+`        as duration
		field BYTES    `\S+(?: \S+)?` as bytes

		state Start
				match `{{KEY}}\s+{{NAME}}\s+{{COUNT}}\s+{{SIZE}}\s+{{UP}}\s+{{ADDRESS}}\s+{{SIXTH}}\s+{{HARDWARE}}\s*\|{{AGE}}\|{{BYTES}}\s*$` then emit

		example "typed"
			input `1 a 007 5 yes 192.0.2.1 2001:DB8::1 AABB.CCDD.EEFF |1w2d|1 KB`
			expect KEY "1", NAME "a", COUNT 7, SIZE 5, UP true, ADDRESS "192.0.2.1", SIXTH "2001:db8::1", HARDWARE "aa:bb:cc:dd:ee:ff", AGE "1w2d", BYTES 1024
		""";

	private const string TYPED_INPUT =
		"""
		1 a 007 5 yes 192.0.2.1 2001:DB8::1 AABB.CCDD.EEFF |1w2d|1 KB
		2 b x -1 maybe 300.1.1.1 gg aa-bb-cc-dd-ee-ff |01:02:03|1G
		3 c -12 18446744073709551615 off 0.0.0.0 :: aa:bb:cc:dd:ee:ff |250ms|10 TiB
		""";

	private static readonly string[] _sharedTemplates =
	[
		TemplateTexts.KEYED_ID_NAME,
		TemplateTexts.KEYED_ID_IP,
		TemplateTexts.KEYED_ID_IP_ABORTING,
		TemplateTexts.UNKEYED_CODE_IP,
		TemplateTexts.UNKEYED_CODE,
		TemplateTexts.UNKEYED_CODE_NAME,
		TemplateTexts.KEYED_SLOT_PORT,
		TemplateTexts.KEYED_ID_SLOT,
		TemplateTexts.KEYED_ID,
		TemplateTexts.KEYED_ID_TAG,
		TemplateTexts.HOSTS,
		TemplateTexts.ADDRESSES,
	];

	[GeneratedRegex(@"\A\uFEFF?(?:[ \t]*(?:#[^\n]*)?\r?\n)*[ \t]*textextract[ \t]+([12])(?=[ \t\r\n#]|\z)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex Header();

	private static string Flip(string text)
	{
		Match match = Header().Match(text);
		Assert.True(match.Success, "The text has no header of version 1 or 2: " + text[..Math.Min(40, text.Length)]);
		Group version = match.Groups[1];
		return string.Concat(text.AsSpan(0, version.Index), "3", text.AsSpan(version.Index + version.Length));
	}

	private static void AssertSameReading(string text, TemplateOptions? options)
	{
		TemplateParseResult original = TextExtractTemplate.Parse(text, options);
		TemplateParseResult flipped = TextExtractTemplate.Parse(Flip(text), options);

		Assert.True(original.Succeeded, "The text is not valid under its own header.");
		Assert.Equal(original.Diagnostics, flipped.Diagnostics);
		Assert.Equal(TemplateDump.Render(original), TemplateDump.Render(flipped));
		Assert.NotNull(original.Template);
		Assert.NotNull(flipped.Template);
		Assert.Equal(3, flipped.Template.FormatVersion);
		Assert.Equal(original.Template.Fields.Select(static field => field.Type), flipped.Template.Fields.Select(static field => field.Type));
		Assert.All(flipped.Template.Fields, static field => Assert.Null(field.Default));
		Assert.Equal(original.Template.ExampleCount, flipped.Template.ExampleCount);
		Assert.Equal(original.Template.CheckExamples(), flipped.Template.CheckExamples());
	}

	private static void AssertSameExtraction(ExtractResult original, ExtractResult flipped)
	{
		AssertSameResult(original, flipped);
		for (int record = 0; record < original.Records.Count; record++)
		{
			for (int i = 0; i < original.Records[record].Count; i++)
			{
				Assert.Equal(original.Records[record][i].Type, flipped.Records[record][i].Type);
				Assert.Equal(original.Records[record][i].Canonical, flipped.Records[record][i].Canonical);
			}
		}
	}

	/// <summary>The dump of every bundled template under the header of version 3 is the committed golden dump of the same template under the header of version 1.</summary>
	[Fact]
	public void Dump_EveryBundledTemplateWithHeaderOfVersion3_MatchesTheGoldenFiles()
	{
		// Arrange
		IReadOnlyList<BundledTemplate> flipped = [.. BundledTemplates.Enumerate(bundle).Select(static template => template with { Text = Flip(template.Text) })];
		IReadOnlyDictionary<string, string> actual = BundleGolden.BuildFiles(flipped);
		IReadOnlyDictionary<string, string> expected = BundleGolden.ReadFiles();

		// Act
		string? difference = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotEmpty(expected);
		Assert.True(difference is null, difference);
	}

	/// <summary>No bundled template changes its reading diagnostics, its fields or its types under the header of version 3.</summary>
	[Fact]
	public void Parse_EveryBundledTemplateWithHeaderOfVersion3_ReadsTheSame()
	{
		// Arrange
		IReadOnlyList<BundledTemplate> templates = BundledTemplates.Enumerate(bundle);

		// Act & Assert
		Assert.NotEmpty(templates);
		foreach (BundledTemplate template in templates)
		{
			AssertSameReading(template.Text, null);
		}
	}

	/// <summary>The flip is about templates of version 1 only: every bundled template is one, and none holds what only version 3 reads.</summary>
	[Fact]
	public void Parse_EveryBundledTemplate_IsOfVersion1WithoutFragments()
	{
		// Arrange
		IReadOnlyList<BundledTemplate> templates = BundledTemplates.Enumerate(bundle);

		// Act
		List<string> different =
		[
			.. templates
				.Where(static template => TextExtractTemplate.ParseOrThrow(template.Text).FormatVersion != 1
					|| template.Text.Contains("{{@", StringComparison.Ordinal)
					|| template.Text.Split('\n').Any(static line => line.TrimStart().StartsWith("fragment", StringComparison.Ordinal)))
				.Select(static template => template.Name),
		];

		// Assert
		Assert.Equal(549, templates.Count);
		Assert.Empty(different);
	}

	/// <summary>The extraction of a curated fixture by the template under the header of version 3 gives the records of the template under version 1.</summary>
	[Fact]
	public void Extract_CuratedFixtureWithHeaderOfVersion3_GivesTheSameRecordsAsVersion1()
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
			TextExtractTemplate[] flipped = [.. lookup.Entry.TemplateNames.Select(name => TextExtractTemplate.ParseOrThrow(Flip(source(name)!)))];
			TemplateSetResult created = TemplateSet.Create(fixture.Id, flipped, [.. lookup.Entry.TemplateNames]);
			Assert.True(created.Succeeded, "The set of the fixture '" + fixture.Id + "' was not created.");
			Assert.NotNull(created.Set);
			string text = Utf8Text.ReadAllText(fixture.RawPath);

			// Act
			ExtractResult version1 = lookup.Set.Extract(text, null, TestContext.Current.CancellationToken);
			ExtractResult version3 = created.Set.Extract(text, null, TestContext.Current.CancellationToken);

			// Assert
			checkedFixtures++;
			if (!version1.Succeeded || !version3.Succeeded || !version1.Records.SequenceEqual(version3.Records) || !version1.Diagnostics.SequenceEqual(version3.Diagnostics))
			{
				different.Add(fixture.Id);
			}
		}

		// Assert
		Assert.True(checkedFixtures > 0);
		Assert.True(different.Count == 0, "Fixtures whose result changed under the header of version 3: " + string.Join(", ", different.Take(5)));
	}

	/// <summary>Every reading vector of the two older versions that is valid under its own header reads the same under version 3.</summary>
	[Fact]
	public void Parse_EveryValidReadingVectorWithHeaderOfVersion3_ReadsTheSame()
	{
		// Arrange
		ReadingVector[] vectors =
		[
			.. ReadingVectorCatalog.All()
				.Concat(ReadingVectorCatalog.FormatVersion2())
				.Concat(ReadingVectorCatalog.VersionOnePins())
				.Where(static vector => Header().IsMatch(vector.Text) && TextExtractTemplate.Parse(vector.Text, vector.Options).Succeeded),
		];

		// Act & Assert
		Assert.Equal(26, vectors.Length);
		foreach (ReadingVector vector in vectors)
		{
			AssertSameReading(vector.Text, vector.Options);
		}
	}

	/// <summary>The shared templates of the sets read the same under version 3, and a set made of the flipped ones gives the same records.</summary>
	[Fact]
	public void Parse_SharedTemplatesWithHeaderOfVersion3_ReadTheSame()
	{
		// Arrange
		string[] templates = [.. _sharedTemplates.Select(Fence)];
		TemplateSet original = TemplateSet.Create("s", [Compile(TemplateTexts.HOSTS), Compile(TemplateTexts.ADDRESSES)], ["h", "a"]).Set!;
		TemplateSet flipped = TemplateSet.Create("s", [Compile(Flip(Fence(TemplateTexts.HOSTS))), Compile(Flip(Fence(TemplateTexts.ADDRESSES)))], ["h", "a"]).Set!;
		string input = Fence(TemplateTexts.HOSTS_AND_ADDRESSES_TEXT);

		// Act & Assert
		foreach (string template in templates)
		{
			AssertSameReading(template, null);
		}

		ExtractResult expected = original.Extract(input);
		Assert.NotEmpty(expected.Records);
		AssertSameExtraction(expected, flipped.Extract(input));
	}

	/// <summary>A typed template of version 2 reads and extracts the same under version 3, typed forms and warnings included, for the spellings of version 2.</summary>
	[Fact]
	public void Extract_TypedTemplateWithHeaderOfVersion3_GivesTheSameTypedRecords()
	{
		// Arrange
		string template = Fence(TYPED_TEMPLATE);
		TextExtractTemplate original = Compile(template);
		TextExtractTemplate flipped = Compile(Flip(template));

		// Act
		ExtractResult expected = original.Extract(Fence(TYPED_INPUT));
		ExtractResult actual = flipped.Extract(Fence(TYPED_INPUT));

		// Assert
		AssertSameReading(template, null);
		Assert.Equal(3, expected.Records.Count);
		Assert.NotEmpty(expected.Diagnostics);
		AssertSameExtraction(expected, actual);
	}

	/// <summary>Under version 3 only the cells in a spelling that version 3 adds change: their texts and every other cell stay as they were.</summary>
	[Fact]
	public void Extract_NewSpellingsWithHeaderOfVersion3_ChangeOnlyTheTypedForms()
	{
		// Arrange: the third record holds only spellings that version 3 adds; the others only spellings of version 2.
		string template = Fence(TYPED_TEMPLATE);
		const string INPUT =
			"1 a 007 5 yes 192.0.2.1 2001:DB8::1 AABB.CCDD.EEFF |1w2d|1 KB\n"
			+ "2 b x -1 maybe 300.1.1.1 gg aabbccddeeff |01:02:03|1G\n"
			+ "3 c 1 1 on 10.0.0.1 ::1 aabb-ccdd-eeff |1 week, 2 days|1.5 GB\n";

		// Act
		ExtractResult older = Compile(template).Extract(INPUT);
		ExtractResult newer = Compile(Flip(template)).Extract(INPUT);

		// Assert
		Assert.Equal(older.Records, newer.Records);
		Assert.Equal(older.Statistics, newer.Statistics);
		List<string> changed = [];
		for (int record = 0; record < older.Records.Count; record++)
		{
			for (int field = 0; field < older.Records[record].Count; field++)
			{
				FieldValue before = older.Records[record][field];
				FieldValue after = newer.Records[record][field];
				if (before.Type != after.Type || before.Canonical != after.Canonical)
				{
					changed.Add((record + 1).ToString(CultureInfo.InvariantCulture) + " " + older.Records[record].FieldNames[field]);
				}
			}
		}

		Assert.Equal(["3 HARDWARE", "3 AGE", "3 BYTES"], changed);
		// The warnings of the age and the byte count vanish; the hardware address of the second record stays invalid.
		Assert.Equal(8, older.Diagnostics.Count(static diagnostic => diagnostic.Code == "TX1101"));
		Assert.Equal(6, newer.Diagnostics.Count(static diagnostic => diagnostic.Code == "TX1101"));
	}
}
