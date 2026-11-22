// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the golden conversion E.GOLDEN-TEMPLATE (Appendix E.7): one complete legacy template that covers every line kind, the
/// option orders, the actions, the brace and backtick escapes and the message escaping, with its exact converted text, with and
/// without the change notice.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportGoldenTests
{
	private const string GOLDEN_SOURCE_PATH = "ntc_templates/templates/golden.textfsm";
	private const string GOLDEN_TAG = "v9.3.0";

	/// <summary>The legacy template of E.GOLDEN-TEMPLATE, decoded from the marker form of the specification.</summary>
	internal static string GoldenLegacy()
	{
		return Decode(Lines(
			"# Golden sample: a comment in column 1",
			@"Value Filldown HOST (\S+)",
			@"Value Required,List IP (\d+\.\d+\.\d+\.\d+)",
			@"Value Key NAME (\w+)",
			@"# Value DISABLED (\S+)",
			@"Value STATE (up|down)<SP><SP><SP>",
			"",
			"Start",
			"  # an indented comment",
			"  ^host ${HOST}<SP>",
			@"  ^name ${NAME}\s{,3}$$ -> Continue",
			"  ^ip ${IP} -> Continue.Record",
			@"  ^\{${HOST}} -> Next",
			"  ^x{${NAME}}`<SP><SP>",
			"<TAB>^state ${STATE} -> Record Done",
			"  ^clear -> Clearall",
			@"  ^bad -> Error ""no \good\ path""",
			"  ^halt -> End",
			"  ^done -> EOF",
			"<SP><TAB>",
			"End",
			"",
			"Done",
			"  ^.+ -> Error",
			"",
			"EOF"));
	}

	/// <summary>The converted text of E.GOLDEN-TEMPLATE without the notice: the part after the notice and its blank line.</summary>
	internal static string GoldenConvertedWithoutNotice()
	{
		return Lines(
			"textextract 1",
			"",
			"# Golden sample: a comment in column 1",
			@"field HOST `\S+` carry",
			@"field IP `\d+\.\d+\.\d+\.\d+` required collect placeholder ""None""",
			@"field NAME `\w+` key",
			@"# Value DISABLED (\S+)",
			"field STATE `up|down`",
			"",
			"state Start",
			"  # an indented comment",
			"  match `host {{HOST}}`",
			@"  match `name {{NAME}}\s{0,3}$` then fall-through",
			"  match `ip {{IP}}` then emit, fall-through",
			@"  match `\{{{HOST}}}`",
			@"  match `x\{{{NAME}}}```",
			"  match `state {{STATE}}` then emit, goto Done",
			"  match `clear` then reset-all",
			@"  match `bad` then abort ""no \\good\\ path""",
			"  match `halt` then stop",
			"  match `done` then finish",
			"",
			"",
			"state Done",
			"  match `.+` then abort",
			"",
			"at-end discard");
	}

	private static ImportOptions GoldenOptions(bool includeNotice)
	{
		return new ImportOptions { SourcePath = GOLDEN_SOURCE_PATH, UpstreamTag = GOLDEN_TAG, IncludeNotice = includeNotice };
	}

	/// <summary>E.GOLDEN-TEMPLATE with the notice: the exact text, and the single diagnostic TX3051 at line 11 (an information).</summary>
	[Fact]
	public void Convert_GoldenTemplateWithNotice_ProducesTheExactText()
	{
		// Arrange
		string legacy = GoldenLegacy();
		string expected = Notice(GOLDEN_SOURCE_PATH, GOLDEN_TAG) + GoldenConvertedWithoutNotice();

		// Act
		ImportResult result = LegacyTemplateImporter.Convert(legacy, GoldenOptions(true));

		// Assert
		AssertConverted(result, expected, "TX3051 11:1");
		Assert.Equal(DiagnosticSeverity.Info, Assert.Single(result.Diagnostics).Severity);
	}

	/// <summary>E.GOLDEN-TEMPLATE without the notice: just the header and the blank line precede the converted lines.</summary>
	[Fact]
	public void Convert_GoldenTemplateWithoutNotice_ProducesTheExactText()
	{
		// Arrange
		string legacy = GoldenLegacy();

		// Act
		ImportResult result = LegacyTemplateImporter.Convert(legacy, GoldenOptions(false));

		// Assert
		AssertConverted(result, GoldenConvertedWithoutNotice(), "TX3051 11:1");
	}

	/// <summary>The text with the notice is the text without it behind the four comment lines and a blank line (section 3.3 of docs/dev/textextract/converter-spec.md, item 1).</summary>
	[Fact]
	public void Convert_GoldenTemplate_NoticeIsAPrefixOfFiveLines()
	{
		// Arrange
		string legacy = GoldenLegacy();

		// Act
		string with = ConvertText(legacy, GoldenOptions(true));
		string without = ConvertText(legacy, GoldenOptions(false));

		// Assert
		string[] withLines = SplitLines(with);
		string[] withoutLines = SplitLines(without);
		Assert.Equal(withoutLines.Length + NOTICE_LINES, withLines.Length);
		Assert.Equal(without, string.Join('\n', withLines.Skip(NOTICE_LINES)) + "\n");
		Assert.All(withLines.Take(4), static line => Assert.StartsWith("#", line, StringComparison.Ordinal));
		Assert.Equal(string.Empty, withLines[4]);
	}

	/// <summary>CR LF between the lines gives the same text and diagnostics, and no carriage return reaches the output.</summary>
	[Fact]
	public void Convert_GoldenTemplateWithCrLf_ProducesTheExactText()
	{
		// Arrange
		string legacy = WithCrLf(GoldenLegacy());

		// Act
		ImportResult result = LegacyTemplateImporter.Convert(legacy, GoldenOptions(true));

		// Assert
		AssertConverted(result, Notice(GOLDEN_SOURCE_PATH, GOLDEN_TAG) + GoldenConvertedWithoutNotice(), "TX3051 11:1");
		Assert.False(result.Text!.Contains('\r', StringComparison.Ordinal));
	}

	/// <summary>A lone CR between the lines gives the same text and diagnostics.</summary>
	[Fact]
	public void Convert_GoldenTemplateWithLoneCr_ProducesTheExactText()
	{
		// Arrange
		string legacy = WithLoneCr(GoldenLegacy());

		// Act
		ImportResult result = LegacyTemplateImporter.Convert(legacy, GoldenOptions(false));

		// Assert
		AssertConverted(result, GoldenConvertedWithoutNotice(), "TX3051 11:1");
	}

	/// <summary>The legacy template without its final line feed gives the same text, which ends with a line feed all the same.</summary>
	[Fact]
	public void Convert_GoldenTemplateWithoutFinalLineFeed_ProducesTheExactText()
	{
		// Arrange
		string legacy = WithoutFinalLineFeed(GoldenLegacy());

		// Act
		ImportResult result = LegacyTemplateImporter.Convert(legacy, GoldenOptions(false));

		// Assert
		AssertConverted(result, GoldenConvertedWithoutNotice(), "TX3051 11:1");
		Assert.EndsWith("\n", result.Text, StringComparison.Ordinal);
	}

	/// <summary>A leading byte-order mark is dropped and does not move the diagnostics (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_GoldenTemplateWithByteOrderMark_ProducesTheExactText()
	{
		// Arrange
		string legacy = WithByteOrderMark(GoldenLegacy());

		// Act
		ImportResult result = LegacyTemplateImporter.Convert(legacy, GoldenOptions(false));

		// Assert
		AssertConverted(result, GoldenConvertedWithoutNotice(), "TX3051 11:1");
		Assert.False(result.Text!.Contains(BYTE_ORDER_MARK, StringComparison.Ordinal));
	}

	/// <summary>Converting the golden template twice gives byte-identical text (section 3.8 of docs/dev/textextract/converter-spec.md), also as UTF-8 bytes without a byte-order mark.</summary>
	[Fact]
	public void Convert_GoldenTemplateTwice_IsByteIdentical()
	{
		// Arrange
		string legacy = GoldenLegacy();

		// Act
		string first = ConvertText(legacy, GoldenOptions(true));
		string second = ConvertText(legacy, GoldenOptions(true));

		// Assert
		byte[] firstBytes = Encoding.UTF8.GetBytes(first);
		Assert.Equal(firstBytes, Encoding.UTF8.GetBytes(second));
		Assert.NotEqual((byte)0xEF, firstBytes[0]);
	}

	/// <summary>The golden text is a valid template: the engine reads it and finds the fields, the key, the states and the end-of-input policy of the source.</summary>
	[Fact]
	public void Convert_GoldenTemplate_ProducesATemplateTheEngineReads()
	{
		// Arrange
		string text = ConvertText(GoldenLegacy(), GoldenOptions(true));

		// Act
		TemplateParseResult parsed = TextExtractTemplate.Parse(text);

		// Assert
		Assert.True(parsed.Succeeded, Describe(parsed.Diagnostics));
		TextExtractTemplate template = parsed.Template!;
		string[] fieldNames = ["HOST", "IP", "NAME", "STATE"];
		string[] keyNames = ["NAME"];
		string[] stateNames = ["Start", "Done"];
		Assert.Equal(fieldNames, template.FieldNames.ToArray());
		Assert.Equal(keyNames, template.KeyFieldNames.ToArray());
		Assert.Equal(stateNames, template.StateNames.ToArray());
		Assert.Equal(AtEndBehavior.Discard, template.AtEnd);
		Assert.Equal(11, template.RuleCount);
		Assert.True(template.Fields[0].IsCarry);
		Assert.True(template.Fields[1].IsRequired);
		Assert.True(template.Fields[1].IsCollect);
		Assert.Equal("None", template.Fields[1].Placeholder);
		Assert.True(template.Fields[2].IsKey);
		Assert.Equal("up|down", template.Fields[3].Pattern);
		Assert.Null(template.Fields[3].Placeholder);
	}

	/// <summary>The golden text follows the layout rules of section 3.7 of docs/dev/textextract/converter-spec.md line by line: no trailing whitespace, a tab only inside a comment, no carriage return.</summary>
	[Fact]
	public void Convert_GoldenTemplate_FollowsTheOutputLayout()
	{
		// Arrange
		string text = ConvertText(GoldenLegacy(), GoldenOptions(true));

		// Act
		string[] lines = SplitLines(text);

		// Assert
		Assert.EndsWith("\n", text, StringComparison.Ordinal);
		Assert.False(text.Contains('\r', StringComparison.Ordinal));
		Assert.All(lines, static line => Assert.Equal(line.TrimEnd(' ', '\t'), line));
		Assert.All(lines, static line => Assert.False(line.Contains('\t', StringComparison.Ordinal)));
	}

	/// <summary>One legacy line gives at most one output line: the 26 lines of the golden template give the 25 lines after the header, the declared End state giving none.</summary>
	[Fact]
	public void Convert_GoldenTemplate_GivesOneOutputLinePerLegacyLineExceptEnd()
	{
		// Arrange
		string legacy = GoldenLegacy();

		// Act
		string text = ConvertText(legacy, GoldenOptions(false));

		// Assert
		string[] legacyLines = SplitLines(legacy);
		string[] outputLines = SplitLines(text);
		Assert.Equal(26, legacyLines.Length);
		Assert.Equal(legacyLines.Length - 1 + 2, outputLines.Length);
	}
}
