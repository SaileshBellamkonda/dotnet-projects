// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

public sealed partial class TemplateImportLayoutTests
{
	/// <summary>The comment cases: the legacy comment line (written with markers) and the line it becomes in the output.</summary>
	public static TheoryData<string, string> CommentCases => new()
	{
		{ "# note", "# note" },
		{ "#note", "#note" },
		{ "#", "#" },
		{ "##", "##" },
		{ "###  spaced  text", "###  spaced  text" },
		{ "# trailing blanks<SP><SP><SP>", "# trailing blanks" },
		{ "# trailing tab<TAB>", "# trailing tab" },
		{ "# trailing mixed<SP><TAB><SP>", "# trailing mixed" },
		{ "<SP># one space indent", "  # one space indent" },
		{ "<SP><SP># two spaces indent", "  # two spaces indent" },
		{ "<SP><SP><SP><SP><SP><SP># six spaces indent", "  # six spaces indent" },
		{ "<TAB># tab indent", "  # tab indent" },
		{ "<SP><TAB><SP># mixed indent", "  # mixed indent" },
		{ "<TAB><TAB>#<SP>deeper tab indent<SP>", "  # deeper tab indent" },
		{ "# a<TAB>tab inside", "# a<TAB>tab inside" },
		{ "<SP><SP>#<TAB>tab after the hash<TAB><TAB>", "  #<TAB>tab after the hash" },
		{ "# Value DISABLED (\\S+)", "# Value DISABLED (\\S+)" },
		{ "# ^rule ${A} -> Record", "# ^rule ${A} -> Record" },
		{ "# `backtick` and \"quote\" and {{braces}}", "# `backtick` and \"quote\" and {{braces}}" },
		{ "# non-ascii: " + NonAscii, "# non-ascii: " + NonAscii },
	};

	// ---------------------------------------------------------------- comments

	/// <summary>
	/// A template comment keeps <c>#</c> and everything after it with trailing whitespace removed, is in column 1 when the source comment
	/// started in column 1, and is indented by exactly two spaces otherwise; a tab inside the comment is kept (sections 3.3 and 3.7 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	/// <param name="written">The legacy comment line, with markers.</param>
	/// <param name="expected">The output line, with markers.</param>
	[Theory]
	[MemberData(nameof(CommentCases))]
	public void Convert_CommentLine_FollowsTheColumnRule(string written, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(written);
		ArgumentNullException.ThrowIfNull(expected);
		string legacy = Decode(Lines(VALUE_A, written, "", "Start", RULE_A));

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Decode(Converted(FIELD_A, expected, "", "state Start", MATCH_A)), text);
	}

	/// <summary>A tab inside a comment is copied unchanged, and it is the only tab that can appear in the output (section 3.7 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_TabInsideAComment_IsKept()
	{
		// Arrange
		string legacy = Decode(Lines("# a<TAB>b<TAB>c", VALUE_A, "", "Start", "  # d<TAB>e", RULE_A));

		// Act
		string text = ConvertText(legacy);

		// Assert
		string[] lines = SplitLines(text);
		Assert.Contains(Decode("# a<TAB>b<TAB>c"), lines);
		Assert.Contains(Decode("  # d<TAB>e"), lines);
		Assert.All(lines.Where(static line => !line.TrimStart().StartsWith('#')), static line => Assert.False(line.Contains('\t', StringComparison.Ordinal)));
	}

	/// <summary>Comments keep their position: before the first Value, among the Values, between the Values and the first state, inside a state, after a blank line and after the last state (appendix A.6).</summary>
	[Fact]
	public void Convert_CommentsAtEveryPosition_KeepTheirPosition()
	{
		// Arrange
		string legacy = Lines(
			"# before everything",
			"# second",
			VALUE_A,
			"# among the values",
			@"Value B (\d+)",
			"# after the values",
			"",
			"# after a blank line",
			"Start",
			"# between header and rule",
			RULE_A,
			"  # inside",
			"  ^b ${B}",
			"# between two rules, column 1",
			"",
			"# before the second header",
			"Other",
			"  ^c",
			"# after the last state");

		// Act
		string text = ConvertText(legacy);

		// Assert
		string expected = Converted(
			"# before everything",
			"# second",
			FIELD_A,
			"# among the values",
			@"field B `\d+`",
			"# after the values",
			"",
			"# after a blank line",
			"state Start",
			"# between header and rule",
			MATCH_A,
			"  # inside",
			"  match `b {{B}}`",
			"# between two rules, column 1",
			"",
			"# before the second header",
			"state Other",
			"  match `c`",
			"# after the last state");
		Assert.Equal(expected, text);
	}

	/// <summary>A comment between a state header and the rules, or between two rules, does not end the block of the state (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_CommentInsideABlock_DoesNotEndTheBlock()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "# c1", RULE_A, "# c2", "# c3", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(FIELD_A, "", "state Start", "# c1", MATCH_A, "# c2", "# c3", "  match `b {{A}}`"));
	}

	/// <summary>A comment after a blank line does not restart a block: the rule behind it is still outside any block (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_CommentAfterBlankLine_DoesNotRestartTheBlock()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "# note", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3020 7:1");
	}
}
