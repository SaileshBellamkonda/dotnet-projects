// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of how an input is split into lines (sections 2.3.1 and 3.2), with the vector D.15 of Appendix D.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class LineTests
{
	/// <summary>A template that appends every line to a list, so that the lines an extraction saw can be read back.</summary>
	private const string LINE_COLLECTOR = "textextract 1\nfield L `.*` collect\nstate Start\n  match `{{L}}`\n";

	/// <summary>Cases of the line splitting: the text, the number of lines it holds and the list of lines as a record (or none).</summary>
	public static TheoryData<string, int, string> SplitCases => new()
	{
		{ string.Empty, 0, string.Empty },
		{ "\n", 1, string.Empty },
		{ "\r\n", 1, string.Empty },
		{ "\r", 1, string.Empty },
		{ "\n\n", 2, string.Empty },
		{ "a", 1, """{"L": ["a"]}""" },
		{ "a\n", 1, """{"L": ["a"]}""" },
		{ "a\nb\n", 2, """{"L": ["a", "b"]}""" },
		{ "a\nb", 2, """{"L": ["a", "b"]}""" },
		{ "a\n\n", 2, """{"L": ["a", ""]}""" },
		{ "a\r\nb\r\n", 2, """{"L": ["a", "b"]}""" },
		{ "a\rb\r", 2, """{"L": ["a", "b"]}""" },
		{ "a\r\rb\n", 3, """{"L": ["a", "", "b"]}""" },
		{ "a\n\rb", 3, """{"L": ["a", "", "b"]}""" },
		{ "a\r\n\r\nb", 3, """{"L": ["a", "", "b"]}""" },
		{ "one\r\ntwo\rthree\n\nfive", 5, """{"L": ["one", "two", "three", "", "five"]}""" },
		{ "  a b  \n", 1, """{"L": ["  a b  "]}""" },
		{ "\ta\t\n", 1, """{"L": ["\ta\t"]}""" },
	};

	/// <summary>D.15: line splitting at CR LF, a lone CR, no final newline, an empty line.</summary>
	[Fact]
	public void Extract_D15_MixedTerminatorsAndEmptyLine_SplitsIntoFiveLinesAndEmitsFour()
	{
		AssertVectorText(
			"""
			textextract 1

			field L  `.*`

			state Start
					match `{{L}}` then emit
			""",
			"one\r\ntwo\rthree\n\nfive",
			"""
			{"L": "one"}
			{"L": "two"}
			{"L": "three"}
			{"L": "five"}
			""",
			Stats(5, 0, 5, 4, 0));
	}

	/// <summary>The text is split at LF, CR LF and a lone CR, with no phantom line after a final terminator (section 3.2 of the TextExtract specification), whatever the input form.</summary>
	/// <param name="text">The text.</param>
	/// <param name="lines">The number of lines the text holds.</param>
	/// <param name="record">The expected record holding the lines, or the empty text for none.</param>
	[Theory]
	[MemberData(nameof(SplitCases))]
	public void Extract_TextWithTerminators_SplitsLikeSection32(string text, int lines, string record)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(record);
		TextExtractTemplate template = Compile(LINE_COLLECTOR);
		string[] expected = record.Length == 0 ? [] : [record];

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(template, text, form);
			Assert.True(result.Succeeded, form.ToString());
			Assert.Equal(lines, result.Statistics.LinesRead);
			Assert.Equal(lines, result.Statistics.RuleMatches);
			Assert.Equal(0, result.Statistics.LinesUnmatched);
			Assert.Equal(expected, Render(result));
		}
	}

	/// <summary>The characters VT, FF, FS, GS, RS, NEL, LS and PS are ordinary characters of a line, not terminators (section 3.9).</summary>
	[Fact]
	public void Extract_OtherLineSeparatorCharacters_AreOrdinaryCharacters()
	{
		// Arrange
		const string LINE = "a\u000Bb\u000Cc\u001Cd\u001De\u001Ef\u0085g\u2028h\u2029i";
		TextExtractTemplate template = Compile("textextract 1\nfield L `.*`\nstate Start\n  match `{{L}}`\n");

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(template, LINE + "\n", form);
			Assert.Equal(1, result.Statistics.LinesRead);
			ExtractRecord record = Assert.Single(result.Records);
			Assert.Equal(LINE, record["L"].Text);
		}
	}

	/// <summary>A captured text never contains a carriage return, also when the line ended in CR LF.</summary>
	[Fact]
	public void Extract_CrLfLines_CapturedTextHasNoCarriageReturn()
	{
		// Arrange
		TextExtractTemplate template = Compile(LINE_COLLECTOR);

		// Act
		ExtractResult result = template.Extract("a\r\nb\r\n");

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.All(record["L"].Items, static item => Assert.DoesNotContain('\r', item));
		Assert.Equal(["a", "b"], record["L"].Items.ToArray());
	}

	/// <summary>A leading U+FEFF of an extraction text is an ordinary character of the first line: nothing of the text is altered.</summary>
	[Fact]
	public void Extract_LeadingByteOrderMark_IsAnOrdinaryCharacterOfTheFirstLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(LINE_COLLECTOR);

		// Act
		ExtractResult result = template.Extract("\uFEFFa\nb\n");

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.Equal(["\uFEFFa", "b"], record["L"].Items.ToArray());
	}

	/// <summary>Nothing is trimmed: leading and trailing blanks stay in the line.</summary>
	[Fact]
	public void Extract_LineWithBlanks_IsNotTrimmed()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield L `.*`\nstate Start\n  match `{{L}}`\n");

		// Act
		ExtractResult result = template.Extract("  x \t \n");

		// Assert
		Assert.Equal("  x \t ", Assert.Single(result.Records)["L"].Text);
	}

	/// <summary>A line is examined exactly once and in order: the captured lines come out in input order.</summary>
	[Fact]
	public void Extract_ManyLines_AreExaminedOnceAndInOrder()
	{
		// Arrange
		const int COUNT = 5000;
		StringBuilder text = new();
		string[] expected = new string[COUNT];
		for (int i = 0; i < COUNT; i++)
		{
			expected[i] = "line " + Inv(i);
			text.Append(expected[i]).Append('\n');
		}

		TextExtractTemplate template = Compile(LINE_COLLECTOR);

		// Act
		ExtractResult result = template.Extract(text.ToString());

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.Equal(expected, record["L"].Items.ToArray());
		Assert.Equal(COUNT, result.Statistics.LinesRead);
	}

	/// <summary>A line that is only a terminator character of another kind than LF is still one empty line: <c>"\r"</c> and <c>"\r\n"</c> both give one.</summary>
	[Fact]
	public void Extract_LoneCarriageReturnAndCrLf_EachGiveOneEmptyLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(LINE_COLLECTOR);

		// Act
		ExtractResult lone = template.Extract("\r");
		ExtractResult pair = template.Extract("\r\n");

		// Assert
		Assert.Equal(1, lone.Statistics.LinesRead);
		Assert.Equal(1, pair.Statistics.LinesRead);
	}
}
