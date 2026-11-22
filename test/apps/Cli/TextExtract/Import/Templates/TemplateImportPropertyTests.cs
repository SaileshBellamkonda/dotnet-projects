// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// The text-preservation property of the importer: for legacy templates generated from the grammar of section 3.1 of docs/dev/textextract/converter-spec.md with a seeded,
/// deterministic generator, conversion succeeds, and the converted text parses with the engine into a template whose field and state
/// names are those of the source. The comments of the source survive in order, the output has one line per legacy line (End aside),
/// and the line terminators of the source, a byte-order mark and a missing final terminator change nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportPropertyTests
{
	/// <summary>The seeds of the generated templates.</summary>
	public static TheoryData<int> Seeds
	{
		get
		{
			TheoryData<int> data = new();
			for (int seed = 1; seed <= 120; seed++)
			{
				data.Add(seed);
			}

			return data;
		}
	}

	/// <summary>The generator is deterministic: the same seed gives the same legacy text, and different seeds give different texts.</summary>
	[Fact]
	public void Generator_SameSeed_GivesTheSameTemplate()
	{
		// Arrange & Act
		GeneratedLegacyTemplate first = TemplateImportGenerator.Generate(7);
		GeneratedLegacyTemplate second = TemplateImportGenerator.Generate(7);
		string[] texts = [.. Enumerable.Range(1, 40).Select(static seed => TemplateImportGenerator.Generate(seed).Legacy).Distinct(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(first.Legacy, second.Legacy);
		Assert.Equal(first.StateNames, second.StateNames);
		Assert.True(texts.Length > 30, "The generator produces too few different templates.");
	}

	/// <summary>The generated templates cover the grammar: across the seeds there are lists, carried, required and key fields, End and EOF states, comments and empty states.</summary>
	[Fact]
	public void Generator_AcrossTheSeeds_CoversTheGrammar()
	{
		// Arrange
		GeneratedLegacyTemplate[] all = [.. Enumerable.Range(1, 120).Select(TemplateImportGenerator.Generate)];

		// Act & Assert
		Assert.Contains(all, static template => template.Fields.Any(static field => field.Collect));
		Assert.Contains(all, static template => template.Fields.Any(static field => field.Carry));
		Assert.Contains(all, static template => template.Fields.Any(static field => field.Required));
		Assert.Contains(all, static template => template.Fields.Any(static field => field.Key));
		Assert.Contains(all, static template => template.Fields.Any(static field => field.Backfill));
		Assert.Contains(all, static template => template.HasEof);
		Assert.Contains(all, static template => template.EndHeaderCount > 0);
		Assert.Contains(all, static template => template.Comments.Count > 0);
		Assert.Contains(all, static template => template.StateNames.Count > 1);
		Assert.Contains(all, static template => template.RuleCount > 5);
		Assert.Contains(all, static template => template.Legacy.Contains("Continue", StringComparison.Ordinal));
		Assert.Contains(all, static template => template.Legacy.Contains("Error", StringComparison.Ordinal));
		Assert.Contains(all, static template => template.Legacy.Contains('\t', StringComparison.Ordinal));
	}

	/// <summary>Conversion succeeds, the converted text parses with the engine, and the template has the field names, the field options, the state names, the number of rules and the end-of-input policy of the source.</summary>
	/// <param name="seed">The seed of the generated template.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedTemplate_SucceedsAndKeepsFieldAndStateNames(int seed)
	{
		// Arrange
		GeneratedLegacyTemplate generated = TemplateImportGenerator.Generate(seed);

		// Act
		ImportResult result = ConvertLegacy(generated.Legacy);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics) + Environment.NewLine + generated.Legacy);
		Assert.NotNull(result.Text);
		Assert.All(result.Diagnostics, static diagnostic => Assert.Contains(diagnostic.Code, AllowedCodes()));
		AssertOutcome(result);

		TemplateParseResult parsed = TextExtractTemplate.Parse(result.Text);
		Assert.True(parsed.Succeeded, Describe(parsed.Diagnostics) + Environment.NewLine + result.Text);
		TextExtractTemplate template = parsed.Template!;
		string[] expectedFieldNames = [.. generated.Fields.Select(static field => field.Name)];
		Assert.Equal(expectedFieldNames, template.FieldNames.ToArray());
		string[] expectedStateNames = [.. generated.StateNames];
		Assert.Equal(expectedStateNames, template.StateNames.ToArray());
		Assert.Equal(generated.RuleCount, template.RuleCount);
		Assert.Equal(generated.HasEof ? AtEndBehavior.Discard : AtEndBehavior.Emit, template.AtEnd);
		Assert.Equal(generated.Fields.Count, template.Fields.Count);
		for (int index = 0; index < generated.Fields.Count; index++)
		{
			ExpectedField expected = generated.Fields[index];
			FieldDefinition actual = template.Fields[index];
			Assert.Equal(expected.Pattern, actual.Pattern);
			Assert.Equal(expected.Carry, actual.IsCarry);
			Assert.Equal(expected.Backfill, actual.IsBackfill);
			Assert.Equal(expected.Collect, actual.IsCollect);
			Assert.Equal(expected.Required, actual.IsRequired);
			Assert.Equal(expected.Key, actual.IsKey);
			Assert.Equal(expected.Collect ? "None" : null, actual.Placeholder);
		}

		string[] expectedKeys = [.. generated.Fields.Where(static field => field.Key).Select(static field => field.Name)];
		Assert.Equal(expectedKeys, template.KeyFieldNames.ToArray());
	}

	/// <summary>The output is laid out as section 3.7 of docs/dev/textextract/converter-spec.md says: one line per legacy line (the End header aside) behind the header and its blank line, comments in order and in the right column, no trailing whitespace, a tab only in a comment, one final line feed.</summary>
	/// <param name="seed">The seed of the generated template.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedTemplate_FollowsTheOutputLayout(int seed)
	{
		// Arrange
		GeneratedLegacyTemplate generated = TemplateImportGenerator.Generate(seed);

		// Act
		string text = ConvertText(generated.Legacy);

		// Assert
		string[] lines = SplitLines(text);
		Assert.EndsWith("\n", text, StringComparison.Ordinal);
		Assert.False(text.Contains('\r', StringComparison.Ordinal));
		Assert.False(text.Contains(BYTE_ORDER_MARK, StringComparison.Ordinal));
		Assert.Equal(generated.LegacyLineCount - generated.EndHeaderCount + 2, lines.Length);
		Assert.Equal("textextract 1", lines[0]);
		Assert.Equal(string.Empty, lines[1]);
		Assert.All(lines, static line => Assert.Equal(line.TrimEnd(' ', '\t'), line));
		Assert.All(lines.Where(static line => !line.TrimStart().StartsWith('#')), static line => Assert.False(line.Contains('\t', StringComparison.Ordinal)));
		string[] comments = [.. lines.Skip(2).Where(static line => line.TrimStart().StartsWith('#'))];
		string[] expectedComments = [.. generated.Comments];
		Assert.Equal(expectedComments, comments);
		Assert.All(lines.Skip(2).Where(static line => line.StartsWith(' ') && line.TrimStart().StartsWith('#')), static line => Assert.StartsWith("  #", line, StringComparison.Ordinal));
		Assert.Equal(generated.HasEof, lines.Contains("at-end discard"));
	}

	/// <summary>Converting twice gives byte-identical text and equal diagnostics; the notice is a prefix of five lines.</summary>
	/// <param name="seed">The seed of the generated template.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedTemplate_IsDeterministicAndNoticeIsAPrefix(int seed)
	{
		// Arrange
		GeneratedLegacyTemplate generated = TemplateImportGenerator.Generate(seed);

		// Act
		ImportResult first = ConvertLegacy(generated.Legacy);
		ImportResult second = ConvertLegacy(generated.Legacy);
		ImportResult noticed = ConvertLegacy(generated.Legacy, Noticed());

		// Assert
		Assert.Equal(Encoding.UTF8.GetBytes(first.Text!), Encoding.UTF8.GetBytes(second.Text!));
		Assert.Equal(first.Diagnostics, second.Diagnostics);
		Assert.Equal(Notice(SOURCE_PATH, UPSTREAM_TAG) + first.Text, noticed.Text);
	}

	/// <summary>CR LF, a lone CR, a missing final terminator and a leading byte-order mark give the same text and the same importer diagnostics (section 3.1 of docs/dev/textextract/converter-spec.md, appendix A.1).</summary>
	/// <param name="seed">The seed of the generated template.</param>
	[Theory]
	[MemberData(nameof(Seeds))]
	public void Convert_GeneratedTemplateWithOtherTerminators_GivesTheSameText(int seed)
	{
		// Arrange
		GeneratedLegacyTemplate generated = TemplateImportGenerator.Generate(seed);
		ImportResult reference = ConvertLegacy(generated.Legacy);

		// Act
		ImportResult crlf = ConvertLegacy(WithCrLf(generated.Legacy));
		ImportResult cr = ConvertLegacy(WithLoneCr(generated.Legacy));
		ImportResult noFinal = ConvertLegacy(WithoutFinalLineFeed(generated.Legacy));
		ImportResult bom = ConvertLegacy(WithByteOrderMark(generated.Legacy));

		// Assert
		Assert.Equal(reference.Text, crlf.Text);
		Assert.Equal(reference.Text, cr.Text);
		Assert.Equal(reference.Text, bom.Text);
		Assert.Equal(reference.Diagnostics, crlf.Diagnostics);
		Assert.Equal(reference.Diagnostics, cr.Diagnostics);
		Assert.Equal(reference.Diagnostics, bom.Diagnostics);
		string[] importerOnly = [.. reference.Diagnostics.Where(static diagnostic => IsImporterCode(diagnostic.Code)).Select(Position)];
		Assert.Equal(importerOnly, noFinal.Diagnostics.Where(static diagnostic => IsImporterCode(diagnostic.Code)).Select(Position).ToArray());
		Assert.Equal(WithoutTrailingBlankLines(reference.Text!, generated), noFinal.Text);
	}

	/// <summary>
	/// Every generated template converts the same way under another current culture (section 3.8 of docs/dev/textextract/converter-spec.md: no environment).
	/// </summary>
	[Fact]
	public void Convert_GeneratedTemplatesUnderAnotherCulture_GiveTheSameText()
	{
		// Arrange
		string[] expected = [.. Enumerable.Range(1, 20).Select(static seed => ConvertText(TemplateImportGenerator.Generate(seed).Legacy))];
		CultureInfo original = CultureInfo.CurrentCulture;

		try
		{
			// Act
			CultureInfo.CurrentCulture = CultureOrInvariant("tr-TR");
			string[] actual = [.. Enumerable.Range(1, 20).Select(static seed => ConvertText(TemplateImportGenerator.Generate(seed).Legacy))];

			// Assert
			Assert.Equal(expected, actual);
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}

	private static string[] AllowedCodes()
	{
		return ["TX3051", "TX0112", "TX0206", "TX0310"];
	}

	private static string WithoutTrailingBlankLines(string converted, GeneratedLegacyTemplate generated)
	{
		// Without its final line feed the legacy text ends in the same line, except that an empty last line disappears:
		// "x\n\n" has the lines "x" and "", while "x\n" has the line "x" only. A whitespace-only last line stays a line.
		return generated.Legacy.EndsWith("\n\n", StringComparison.Ordinal) ? converted[..^1] : converted;
	}
}
