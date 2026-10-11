// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the run-time diagnostic TX1001 (Aborted, section 6.3 of the TextExtract specification), with the vectors E.TX1001.a, E.TX1001.b and E.TX1001.c of
/// Appendix E and the bounded excerpts of section 6.1.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class AbortDiagnosticTests
{
	private const string ABORT_ALL = "textextract 1\nfield N `\\d+`\nstate Start\n  match `.*` then abort";

	/// <summary>E.TX1001.a: a bare <c>abort</c> has no text part in its message.</summary>
	[Fact]
	public void Extract_ETX1001a_BareAbort_MessageHasNoTextPart()
	{
		AssertFailureVector(
			"""
			textextract 1
			field N `\d+`
			state Start
					match `.` then abort
			""",
			"oops\n",
			"TX1001",
			1,
			"Extraction aborted by the rule at template line 4 in state 'Start': input line 1 is 'oops'.",
			Stats(1, 0, 1, 0, 0));
	}

	/// <summary>E.TX1001.b: an empty string is the same as no string.</summary>
	[Fact]
	public void Extract_ETX1001b_AbortWithEmptyString_MessageHasNoTextPart()
	{
		AssertFailureVector(
			"""
			textextract 1
			field N `\d+`
			state Start
					match `.` then abort ""
			""",
			"oops\n",
			"TX1001",
			1,
			"Extraction aborted by the rule at template line 4 in state 'Start': input line 1 is 'oops'.",
			Stats(1, 0, 1, 0, 0));
	}

	/// <summary>E.TX1001.c: template text and the excerpt are cut to 64 characters followed by <c>...</c>; the tab in the input is shown as <c>?</c>.</summary>
	[Fact]
	public void Extract_ETX1001c_LongMessageAndLongLine_AreCutTo64Characters()
	{
		// Arrange
		string template = "textextract 1\nfield N `\\d+`\nstate Start\n  match `.` then abort \"" + new string('m', 70) + "\"\n";
		string input = new string('x', 70) + "\ttab\n";
		string expected = "Extraction aborted by the rule at template line 4 in state 'Start' (" + new string('m', 64) + "...): input line 1 is '" + new string('x', 64) + "...'.";

		// Act & Assert
		AssertFailureVector(template, input, "TX1001", 1, expected, Stats(1, 0, 1, 0, 0));
	}

	/// <summary>The abort string is shown with its escapes decoded.</summary>
	[Fact]
	public void Extract_AbortStringWithEscapes_IsShownDecoded()
	{
		AssertFailureVector(
			"""
			textextract 1
			field N `\d+`
			state Start
					match `.` then abort "say \"hi\" \\ bye"
			""",
			"oops\n",
			"TX1001",
			1,
			"Extraction aborted by the rule at template line 4 in state 'Start' (say \"hi\" \\ bye): input line 1 is 'oops'.",
			Stats(1, 0, 1, 0, 0));
	}

	/// <summary>The message names the state of the rule that aborted and the template line of the rule.</summary>
	[Fact]
	public void Extract_AbortInASecondState_NamesThatStateAndTheTemplateLineOfTheRule()
	{
		// Arrange
		string template = "textextract 1\n\nfield N `\\d+`\n\nstate First\n  match `go` then goto Other_2\n\nstate Other_2\n  match `n{{N}}` then emit\n  match `.` then abort \"bad\"\n";

		// Act & Assert
		AssertFailureVector(
			template,
			"n1\ngo\nn2\nzzz\n",
			"TX1001",
			4,
			"Extraction aborted by the rule at template line 10 in state 'Other_2' (bad): input line 4 is 'zzz'.",
			Stats(4, 1, 3, 1, 0));
	}

	/// <summary>The diagnostic points at the input line, with column 0 and no source.</summary>
	[Fact]
	public void Extract_Abort_DiagnosticPointsAtTheInputLine()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `n{{N}}` then emit\n  match `.` then abort\n");

		// Act
		ExtractResult result = template.Extract("n1\nn2\nbad\nn3\n");

		// Assert
		Diagnostic error = AssertFailure(template, result, "TX1001", 3);
		Assert.Equal(DiagnosticSeverity.Error, error.Severity);
		Assert.Equal(0, error.Column);
		Assert.Null(error.Source);
		Assert.Equal("TX1001 Error at 3:0: " + error.Message, error.ToString());
	}

	/// <summary>An excerpt of exactly 64 characters is shown whole, one of 65 is cut after the 64th with <c>...</c>.</summary>
	[Fact]
	public void Extract_ExcerptAtTheBoundary_IsCutOnlyBeyond64Characters()
	{
		// Arrange
		TextExtractTemplate template = Compile(ABORT_ALL + "\n");

		// Act
		ExtractResult exact = template.Extract(new string('y', 64) + "\n");
		ExtractResult longer = template.Extract(new string('y', 65) + "\n");

		// Assert
		Assert.EndsWith("input line 1 is '" + new string('y', 64) + "'.", exact.Diagnostics[^1].Message, StringComparison.Ordinal);
		Assert.EndsWith("input line 1 is '" + new string('y', 64) + "...'.", longer.Diagnostics[^1].Message, StringComparison.Ordinal);
	}

	/// <summary>An empty line is shown as an empty excerpt.</summary>
	[Fact]
	public void Extract_AbortOnAnEmptyLine_ShowsAnEmptyExcerpt()
	{
		// Arrange
		TextExtractTemplate template = Compile(ABORT_ALL + "\n");

		// Act
		ExtractResult result = template.Extract("\n");

		// Assert
		Assert.EndsWith("input line 1 is ''.", AssertFailure(template, result, "TX1001", 1).Message, StringComparison.Ordinal);
	}

	/// <summary>Every control character of the excerpt (category Cc, tab included) is shown as <c>?</c>, and other characters are left alone.</summary>
	[Fact]
	public void Extract_ExcerptWithControlCharacters_ShowsThemAsQuestionMarks()
	{
		// Arrange
		TextExtractTemplate template = Compile(ABORT_ALL + "\n");
		string line = "a\tb\u0001c\u007Fd\u0085e\0f g\u2028h";

		// Act
		ExtractResult result = template.Extract(line + "\n");

		// Assert
		Assert.EndsWith("input line 1 is 'a?b?c?d?e?f g\u2028h'.", AssertFailure(template, result, "TX1001", 1).Message, StringComparison.Ordinal);
	}

	/// <summary>A control character of the abort text, a tab included, is shown as <c>?</c>.</summary>
	[Fact]
	public void Extract_AbortTextWithTab_ShowsAQuestionMark()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `.` then abort \"a\tb\"\n");

		// Act
		ExtractResult result = template.Extract("x\n");

		// Assert
		Assert.Contains(" (a?b): input line 1", AssertFailure(template, result, "TX1001", 1).Message, StringComparison.Ordinal);
	}

	/// <summary>A cut never splits a surrogate pair: when the 64th character is the first half of a pair, the cut is one character earlier.</summary>
	[Fact]
	public void Extract_ExcerptWhoseCutWouldSplitASurrogatePair_CutsOneCharacterEarlier()
	{
		// Arrange
		TextExtractTemplate template = Compile(ABORT_ALL + "\n");
		string face = char.ConvertFromUtf32(0x1F600);
		string splitting = new string('z', 63) + face + "tail";
		string whole = new string('z', 62) + face + "tail";

		// Act
		ExtractResult splitResult = template.Extract(splitting + "\n");
		ExtractResult wholeResult = template.Extract(whole + "\n");

		// Assert
		Assert.EndsWith("input line 1 is '" + new string('z', 63) + "...'.", splitResult.Diagnostics[^1].Message, StringComparison.Ordinal);
		Assert.EndsWith("input line 1 is '" + new string('z', 62) + face + "...'.", wholeResult.Diagnostics[^1].Message, StringComparison.Ordinal);
	}

	/// <summary>The same rule for the abort text: a surrogate pair is not split by the cut at 64 characters.</summary>
	[Fact]
	public void Extract_AbortTextWhoseCutWouldSplitASurrogatePair_CutsOneCharacterEarlier()
	{
		// Arrange
		string face = char.ConvertFromUtf32(0x1F600);
		string message = new string('a', 63) + face + "tail";
		TextExtractTemplate template = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `.` then abort \"" + message + "\"\n");

		// Act
		ExtractResult result = template.Extract("x\n");

		// Assert
		Assert.Contains(" (" + new string('a', 63) + "...): input line 1", AssertFailure(template, result, "TX1001", 1).Message, StringComparison.Ordinal);
	}

	/// <summary>The abort message is at most 64 characters, followed by <c>...</c> only when longer.</summary>
	[Fact]
	public void Extract_AbortTextAtTheBoundary_IsCutOnlyBeyond64Characters()
	{
		// Arrange
		TextExtractTemplate exact = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `.` then abort \"" + new string('q', 64) + "\"\n");
		TextExtractTemplate longer = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `.` then abort \"" + new string('q', 65) + "\"\n");

		// Act
		ExtractResult exactResult = exact.Extract("x\n");
		ExtractResult longerResult = longer.Extract("x\n");

		// Assert
		Assert.Contains(" (" + new string('q', 64) + "): input line 1", exactResult.Diagnostics[^1].Message, StringComparison.Ordinal);
		Assert.Contains(" (" + new string('q', 64) + "...): input line 1", longerResult.Diagnostics[^1].Message, StringComparison.Ordinal);
	}

	/// <summary>Only TX1001 echoes input text: the other failures name no part of the line.</summary>
	[Fact]
	public void Extract_OtherFailures_DoNotEchoTheInputText()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n");
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = 5, MaxRecords = 1 });

		// Act
		ExtractResult tooLong = template.Extract("1\nSECRETSECRET\n", options);
		ExtractResult tooMany = template.Extract("1\n2\n", options);

		// Assert
		Assert.DoesNotContain("SECRET", tooLong.Diagnostics[^1].Message, StringComparison.Ordinal);
		Assert.Equal("TX1003", tooLong.Diagnostics[^1].Code);
		Assert.Equal("TX1004", tooMany.Diagnostics[^1].Code);
	}

	/// <summary><c>abort</c> on the very first line fails with no earlier row, and the failed run holds no record.</summary>
	[Fact]
	public void Extract_AbortOnTheFirstLine_FailsWithNothingEmitted()
	{
		// Arrange
		TextExtractTemplate template = Compile(ABORT_ALL + "\n");

		// Act
		ExtractResult result = template.Extract("first\nsecond\n");

		// Assert
		AssertFailure(template, result, "TX1001", 1);
		Assert.Equal(Stats(1, 0, 1, 0, 0), result.Statistics);
	}

	/// <summary>The failure of a reader run leaves the lines after the aborting line unread.</summary>
	[Fact]
	public void Extract_AbortWithAReader_DoesNotReadBeyondTheAbortingLine()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `n{{N}}` then emit\n  match `bad` then abort\n");
		using ObservedReader reader = new("n1\nbad\nn2\nn3\n");

		// Act
		ExtractResult result = template.Extract(reader);

		// Assert
		AssertFailure(template, result, "TX1001", 2);
		Assert.Equal(2, reader.LinesReturned);
		Assert.Equal("n2\nn3\n", reader.ReadToEnd());
	}
}
