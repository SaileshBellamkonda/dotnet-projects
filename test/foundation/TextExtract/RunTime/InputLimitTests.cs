// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the run-time diagnostic TX1002 (InputTooLarge) and of <c>MaxInputChars</c> (sections 6.3 and 7.3), with the vectors
/// E.TX1002.a to E.TX1002.d of Appendix E and the boundaries of the character count for strings, spans and readers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class InputLimitTests
{
	private const string NUMBERS = "textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n";

	private const string ANY_LINE = "textextract 1\nfield L `.*`\nstate Start\n  match `{{L}}` then emit\n";

	/// <summary>Cases of the character count: the text, the limit, whether a string passes, whether a reader passes and the line at which a reader fails.</summary>
	public static TheoryData<string, int, bool, bool, int> BoundaryCases => new()
	{
		{ "12\n34\n", 6, true, true, 0 },
		{ "12\n34\n", 5, false, false, 2 },
		{ "12\r\n34\r\n", 6, false, true, 0 },
		{ "12\r\n34\r\n", 5, false, false, 2 },
		{ "12\r\n34\r\n", 8, true, true, 0 },
		{ "12\n34", 5, true, false, 2 },
		{ "12\n34", 6, true, true, 0 },
		{ "12\n34", 4, false, false, 2 },
		{ "a", 1, true, false, 1 },
		{ "a", 2, true, true, 0 },
		{ "a\n", 2, true, true, 0 },
		{ "a\n", 1, false, false, 1 },
		{ "ab\rcd\r", 6, true, true, 0 },
		{ "ab\rcd\r", 5, false, false, 2 },
		{ string.Empty, 1, true, true, 0 },
	};

	/// <summary>E.TX1002.a: a string longer than the limit fails before the first line, with line 0 and no line read.</summary>
	[Fact]
	public void Extract_ETX1002a_StringLongerThanTheLimit_FailsBeforeTheFirstLine()
	{
		AssertFailureVector(
			NUMBERS,
			"1\n2\n3\n4\n5\n6\n7\n8\n9\n",
			"TX1002",
			0,
			"The input exceeds 10 characters.",
			Stats(0, 0, 0, 0, 0),
			With(ExtractLimits.Default with { MaxInputChars = 10 }),
			StringForms());
	}

	/// <summary>E.TX1002.b: the same limit on a reader counts each line plus one, and the fourth line is the one that fails.</summary>
	[Fact]
	public void Extract_ETX1002b_ReaderPastTheLimit_FailsAtTheFourthLine()
	{
		AssertFailureVector(
			NUMBERS,
			"11\n22\n33\n44\n55\n",
			"TX1002",
			4,
			"The input exceeds 10 characters.",
			Stats(3, 0, 3, 3, 0),
			With(ExtractLimits.Default with { MaxInputChars = 10 }),
			ReaderForms());
	}

	/// <summary>E.TX1002.b: the reader is read four times, and the rest stays unread.</summary>
	[Fact]
	public void Extract_ETX1002b_ReaderPastTheLimit_ReadsExactlyFourLines()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = 10 });
		using ObservedReader reader = new("11\n22\n33\n44\n55\n");

		// Act
		ExtractResult result = template.Extract(reader, options);

		// Assert
		AssertFailure(template, result, "TX1002", 4, "The input exceeds 10 characters.");
		Assert.Equal(4, reader.LinesReturned);
		Assert.Equal("55\n", reader.ReadToEnd());
	}

	/// <summary>E.TX1002.b through <c>ExtractAsync</c>: the same four lines are read.</summary>
	[Fact]
	public void ExtractAsync_ETX1002b_ReaderPastTheLimit_ReadsExactlyFourLines()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = 10 });
		using ObservedReader reader = new("11\n22\n33\n44\n55\n");

		// Act
		ExtractResult result = RunAsync(template, reader, options);

		// Assert
		AssertFailure(template, result, "TX1002", 4, "The input exceeds 10 characters.");
		Assert.Equal(4, reader.LinesReturned);
	}

	/// <summary>E.TX1002.c: a string of exactly the limit, without final newline, is within the limit.</summary>
	[Fact]
	public void Extract_ETX1002c_StringOfExactlyTheLimit_IsWithinTheLimit()
	{
		AssertVectorText(
			NUMBERS,
			"1234567890",
			"""
			{"N": "1234567890"}
			""",
			Stats(1, 0, 1, 1, 0),
			With(ExtractLimits.Default with { MaxInputChars = 10 }),
			StringForms());
	}

	/// <summary>E.TX1002.d: the same text on a reader fails, because the line counts its length plus one.</summary>
	[Fact]
	public void Extract_ETX1002d_ReaderOfExactlyTheLimit_FailsBecauseTheLineCountsOneMore()
	{
		AssertFailureVector(
			NUMBERS,
			"1234567890",
			"TX1002",
			1,
			"The input exceeds 10 characters.",
			Stats(0, 0, 0, 0, 0),
			With(ExtractLimits.Default with { MaxInputChars = 10 }),
			ReaderForms());
	}

	/// <summary>E.TX1002.d: the one line is read and not examined.</summary>
	[Fact]
	public void Extract_ETX1002d_ReaderOfExactlyTheLimit_ReadsOneLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using ObservedReader reader = new("1234567890");

		// Act
		ExtractResult result = template.Extract(reader, With(ExtractLimits.Default with { MaxInputChars = 10 }));

		// Assert
		AssertFailure(template, result, "TX1002", 1);
		Assert.Equal(1, reader.LinesReturned);
	}

	/// <summary>The boundary of the character count: a string counts its characters, terminators included; a reader counts each line plus one.</summary>
	/// <param name="text">The text.</param>
	/// <param name="limit">The limit.</param>
	/// <param name="stringPasses">Whether the string forms pass.</param>
	/// <param name="readerPasses">Whether the reader forms pass.</param>
	/// <param name="readerFailLine">The line at which the reader forms fail, when they do.</param>
	[Theory]
	[MemberData(nameof(BoundaryCases))]
	public void Extract_TextAtTheBoundary_StringAndReaderCountDifferently(string text, int limit, bool stringPasses, bool readerPasses, int readerFailLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		TextExtractTemplate template = Compile(ANY_LINE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = limit });

		// Act & Assert
		foreach (InputForm form in StringForms())
		{
			ExtractResult result = RunForm(template, text, form, options);
			if (stringPasses)
			{
				Assert.True(result.Succeeded, form + ": " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
			}
			else
			{
				AssertFailure(template, result, "TX1002", 0);
				Assert.Equal(Stats(0, 0, 0, 0, 0), result.Statistics);
			}
		}

		foreach (InputForm form in ReaderForms())
		{
			ExtractResult result = RunForm(template, text, form, options);
			if (readerPasses)
			{
				Assert.True(result.Succeeded, form + ": " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
			}
			else
			{
				AssertFailure(template, result, "TX1002", readerFailLine);
			}
		}
	}

	/// <summary>A text at the limit and a text one beyond it, as a string and as a span, pass and fail respectively.</summary>
	/// <param name="limit">The limit.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(10)]
	[InlineData(100)]
	public void Extract_StringOneBeyondTheLimit_FailsWhereTheLimitItselfPasses(int limit)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = limit });
		string atLimit = new('x', limit);
		string beyond = new('x', limit + 1);

		// Act
		ExtractResult passed = template.Extract(atLimit, options);
		ExtractResult passedSpan = template.Extract(atLimit.AsSpan(), options);
		ExtractResult failed = template.Extract(beyond, options);
		ExtractResult failedSpan = template.Extract(beyond.AsSpan(), options);

		// Assert
		Assert.True(passed.Succeeded);
		Assert.True(passedSpan.Succeeded);
		AssertFailure(template, failed, "TX1002", 0);
		AssertFailure(template, failedSpan, "TX1002", 0);
	}

	/// <summary>The message names the limit that was exceeded.</summary>
	/// <param name="limit">The limit.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(7)]
	[InlineData(250)]
	public void Extract_ExceededLimit_MessageNamesTheLimit(int limit)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);

		// Act
		ExtractResult result = template.Extract(new string('x', limit + 1), With(ExtractLimits.Default with { MaxInputChars = limit }));

		// Assert
		AssertFailure(template, result, "TX1002", 0, "The input exceeds " + Inv(limit) + " characters.");
	}

	/// <summary>The failure of a string run is the same under another culture: no operation consults the current culture.</summary>
	[Fact]
	public void Extract_ExceededLimitUnderAnotherCulture_GivesTheSameMessage()
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = 1000 });
		string text = new('x', 1001);
		CultureInfo original = CultureInfo.CurrentCulture;
		try
		{
			// Act
			string baseline = template.Extract(text, options).Diagnostics[^1].Message;
			CultureInfo.CurrentCulture = CultureOrInvariant("de-DE");
			string german = template.Extract(text, options).Diagnostics[^1].Message;

			// Assert
			Assert.Equal(baseline, german);
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}

	/// <summary>The default limit is 32 Mi characters: a string just above it fails with TX1002, while one at it passes the check (and fails the line limit instead).</summary>
	[Fact]
	public void Extract_DefaultLimit_Is33554432Characters()
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		const int LIMIT = 33_554_432;

		// Act
		ExtractResult above = template.Extract(new string('a', LIMIT + 1));
		ExtractResult atLimit = template.Extract(new string('a', LIMIT));

		// Assert
		AssertFailure(template, above, "TX1002", 0);
		AssertFailure(template, atLimit, "TX1003", 1);
		Assert.Equal(Stats(0, 0, 0, 0, 0), above.Statistics);
		Assert.Equal(Stats(0, 0, 0, 0, 0), atLimit.Statistics);
	}

	/// <summary>With the limit exceeded, the extraction through <c>ExtractAsync</c> fails the same way.</summary>
	[Fact]
	public async Task ExtractAsync_ReaderPastTheLimit_FailsLikeTheSynchronousForm()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = 10 });
		using StringReader reader = new("11\n22\n33\n44\n55\n");

		// Act
		ExtractResult result = await template.ExtractAsync(reader, options);

		// Assert
		AssertFailure(template, result, "TX1002", 4, "The input exceeds 10 characters.");
		Assert.Equal(Stats(3, 0, 3, 3, 0), result.Statistics);
	}
}
