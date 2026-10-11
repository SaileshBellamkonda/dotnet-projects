// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the run-time diagnostic TX1003 (LineTooLong) and of <c>MaxLineChars</c> (sections 6.3 and 7.3), with the vector E.TX1003 of
/// Appendix E and the boundaries of the limit. A string or a span gives the length of the line; a reader is not read to the end of such
/// a line, so it says that the line has more than the limit.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class LineLimitTests
{
	private const string NUMBERS = "textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n";

	private const string ANY_LINE = "textextract 1\nfield L `.*`\nstate Start\n  match `{{L}}` then emit\n";

	/// <summary>E.TX1003: a line longer than the limit fails the extraction, and the line is not counted as read.</summary>
	[Fact]
	public void Extract_ETX1003_LineLongerThanTheLimit_FailsWithoutCountingTheLine()
	{
		AssertFailureVector(
			NUMBERS,
			"1\nabcdefgh\n",
			"TX1003",
			2,
			"Input line 2 has 8 characters; the limit is 5.",
			Stats(1, 0, 1, 1, 0),
			With(ExtractLimits.Default with { MaxLineChars = 5 }),
			StringForms());
		AssertFailureVector(
			NUMBERS,
			"1\nabcdefgh\n",
			"TX1003",
			2,
			"Input line 2 has more than 5 characters; the limit is 5.",
			Stats(1, 0, 1, 1, 0),
			With(ExtractLimits.Default with { MaxLineChars = 5 }),
			ReaderForms());
	}

	/// <summary>A line of exactly the limit passes, one character more fails, whatever the input form.</summary>
	/// <param name="limit">The limit.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(5)]
	[InlineData(64)]
	[InlineData(1000)]
	public void Extract_LineAtTheLimit_PassesAndOneBeyondFails(int limit)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = limit });
		string atLimit = new string('x', limit) + "\n";
		string beyond = new string('x', limit + 1) + "\n";

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult passed = RunForm(template, atLimit, form, options);
			Assert.True(passed.Succeeded, form.ToString());
			Assert.Equal(Stats(1, 0, 1, 1, 0), passed.Statistics);

			ExtractResult failed = RunForm(template, beyond, form, options);
			string length = StringForms().Contains(form) ? Inv(limit + 1) : "more than " + Inv(limit);
			AssertFailure(template, failed, "TX1003", 1, "Input line 1 has " + length + " characters; the limit is " + Inv(limit) + ".");
			Assert.Equal(Stats(0, 0, 0, 0, 0), failed.Statistics);
		}
	}

	/// <summary>The line terminator is not part of the line: a line of the limit followed by CR LF, CR or LF passes.</summary>
	/// <param name="terminator">The terminator.</param>
	[Theory]
	[InlineData("\n")]
	[InlineData("\r\n")]
	[InlineData("\r")]
	public void Extract_LineAtTheLimitWithTerminator_TheTerminatorIsNotCounted(string terminator)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(terminator);
		TextExtractTemplate template = Compile(ANY_LINE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = 5 });

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(template, "abcde" + terminator + "fghij" + terminator, form, options);
			Assert.True(result.Succeeded, form.ToString());
			Assert.Equal(Stats(2, 0, 2, 2, 0), result.Statistics);
		}
	}

	/// <summary>A line of the limit without a final terminator passes.</summary>
	[Fact]
	public void Extract_LastLineAtTheLimitWithoutTerminator_Passes()
	{
		AssertVectorText(
			ANY_LINE,
			"ab\ncdefg",
			"""
			{"L": "ab"}
			{"L": "cdefg"}
			""",
			Stats(2, 0, 2, 2, 0),
			With(ExtractLimits.Default with { MaxLineChars = 5 }));
	}

	/// <summary>An empty line is within a limit of 1.</summary>
	[Fact]
	public void Extract_EmptyLineWithLimitOfOne_Passes()
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);

		// Act
		ExtractResult result = template.Extract("\n\na\n", With(ExtractLimits.Default with { MaxLineChars = 1 }));

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(Stats(3, 0, 3, 1, 0), result.Statistics);
	}

	/// <summary>The first line over the limit decides: earlier rows are counted but not returned, later lines are not read.</summary>
	[Fact]
	public void Extract_SeveralLongLines_TheFirstOneIsReported()
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = 3 });
		using ObservedReader reader = new("ab\ncd\nefghi\njklmn\nop\n");

		// Act
		ExtractResult result = template.Extract(reader, options);

		// Assert
		AssertFailure(template, result, "TX1003", 3, "Input line 3 has more than 3 characters; the limit is 3.");
		Assert.Equal(Stats(2, 0, 2, 2, 0), result.Statistics);
		Assert.Equal(3, reader.LinesReturned);
		Assert.Equal("jklmn\nop\n", reader.ReadToEnd());
	}

	/// <summary>A line over the limit fails even when no rule could match it.</summary>
	[Fact]
	public void Extract_LongLineNoRuleMatches_StillFails()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ExtractResult result = template.Extract("zzzzzz\n", With(ExtractLimits.Default with { MaxLineChars = 5 }));

		// Assert
		AssertFailure(template, result, "TX1003", 1);
	}

	/// <summary>The default limit is 65,536 characters.</summary>
	[Fact]
	public void Extract_DefaultLimit_Is65536Characters()
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult passed = RunForm(template, new string('a', 65_536) + "\n", form);
			Assert.True(passed.Succeeded, form.ToString());
			Assert.Equal(65_536, Assert.Single(passed.Records)["L"].Text.Length);

			ExtractResult failed = RunForm(template, "ok\n" + new string('a', 65_537) + "\n", form);
			string length = StringForms().Contains(form) ? "65537" : "more than 65536";
			AssertFailure(template, failed, "TX1003", 2, "Input line 2 has " + length + " characters; the limit is 65536.");
		}
	}

	/// <summary>The failure is the same through the asynchronous reader form.</summary>
	[Fact]
	public void ExtractAsync_LineLongerThanTheLimit_FailsLikeTheSynchronousForm()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using ObservedReader reader = new("1\nabcdefgh\n3\n");

		// Act
		ExtractResult result = RunAsync(template, reader, With(ExtractLimits.Default with { MaxLineChars = 5 }));

		// Assert
		AssertFailure(template, result, "TX1003", 2, "Input line 2 has more than 5 characters; the limit is 5.");
		Assert.Equal(Stats(1, 0, 1, 1, 0), result.Statistics);
		Assert.Equal(2, reader.LinesReturned);
	}
}
