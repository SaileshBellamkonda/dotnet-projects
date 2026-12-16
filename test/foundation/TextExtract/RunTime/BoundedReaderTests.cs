// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Running;
using GoldBull.TextExtract.Shared;
using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.FormRuns;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of how a reader is read: in chunks of at most 4,096 characters through the reads of characters, split at the terminators of
/// <see cref="TextReader.ReadLine"/>, and refused as soon as a line is over the line limit or over what is left of the input limit,
/// so that a line is never held in full before it is refused; and of a reader that gives its text only through its reading of
/// lines, which is read that way with the same limits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator makes the generated texts reproducible; nothing here is security relevant.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed partial class BoundedReaderTests
{
	private const int CHUNK = 4096;

	private const string ANY_LINE = "textextract 1\nfield L `.*`\nstate Start\n  match `{{L}}` then emit\n";

	/// <summary>Cases where a line is over a limit: the input limit, the line limit, the text, the code and the line.</summary>
	public static TheoryData<int, int, string, string, int> RefusedLines => new()
	{
		{ 100, 5, "abcdefghij\n", "TX1003", 1 },
		{ 4, 5, "abcdefghij\n", "TX1002", 1 },
		{ 6, 5, "abcdefghij\n", "TX1002", 1 },
		{ 8, 5, "abcdefghij\n", "TX1003", 1 },
		{ 5, 5, "abcde\n", "TX1002", 1 },
		{ 11, 5, "abcd\nabcdefghij\n", "TX1002", 2 },
		{ 100, 5, "abcd\nabcdefghij\n", "TX1003", 2 },
		{ 3, 5, "12\n\n", "TX1002", 2 },
	};

	/// <summary>The padding of the first line, which moves a terminator across the end of the first chunk, and the terminator.</summary>
	public static TheoryData<int, string> ChunkBoundaries => new()
	{
		{ 4094, "\r" },
		{ 4094, "\r\n" },
		{ 4095, "\r" },
		{ 4095, "\n" },
		{ 4095, "\r\n" },
		{ 4096, "\r" },
		{ 4096, "\n" },
		{ 4096, "\r\n" },
		{ 8191, "\r\n" },
	};

	private static ExtractResult Read(IExtractor extractor, TextReader reader, bool asynchronous, ExtractOptions? options = null)
	{
		return asynchronous ? RunAsync(extractor, reader, options) : extractor.Extract(reader, options);
	}

	/// <summary>A line that does not end is refused after at most the limit and one chunk of characters, and the message gives no length.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_EndlessLine_FailsAfterAtMostTheLimitAndOneChunk(bool asynchronous)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		using EndlessReader reader = new(string.Empty);

		// Act
		ExtractResult result = Read(template, reader, asynchronous, With(ExtractLimits.Default with { MaxLineChars = 16 }));

		// Assert
		Assert.InRange(reader.Consumed, 17, 16 + CHUNK);
		AssertFailure(template, result, "TX1003", 1, "Input line 1 has more than 16 characters; the limit is 16.");
		Assert.Equal(Stats(0, 0, 0, 0, 0), result.Statistics);
	}

	/// <summary>A line that does not end after lines that do is refused at its own number, and the earlier lines were examined.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_EndlessLineAfterShortLines_FailsAtItsOwnNumber(bool asynchronous)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		using EndlessReader reader = new("1\n2\n");

		// Act
		ExtractResult result = Read(template, reader, asynchronous, With(ExtractLimits.Default with { MaxLineChars = 16 }));

		// Assert
		Assert.InRange(reader.Consumed, 4 + 17, 4 + 16 + CHUNK);
		AssertFailure(template, result, "TX1003", 3, "Input line 3 has more than 16 characters; the limit is 16.");
		Assert.Equal(Stats(2, 0, 2, 2, 0), result.Statistics);
	}

	/// <summary>A line that does not end is refused by the input limit after at most that limit and one chunk of characters.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_EndlessLineOverTheInputLimit_FailsAfterAtMostThatLimitAndOneChunk(bool asynchronous)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		using EndlessReader reader = new(string.Empty);

		// Act
		ExtractResult result = Read(template, reader, asynchronous, With(ExtractLimits.Default with { MaxInputChars = 100 }));

		// Assert
		Assert.InRange(reader.Consumed, 100, 100 + CHUNK);
		AssertFailure(template, result, "TX1002", 1, "The input exceeds 100 characters.");
	}

	/// <summary>A set of several templates stops reading a line that does not end, and its first template reports it.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_SetOverAnEndlessLine_StopsReadingAndFailsAtTheLine(bool asynchronous)
	{
		// Arrange
		TemplateSet set = TemplateSet.Create("set", [Compile(KEYED_ID), Compile(KEYED_ID_TAG)], ["first", "second"]).Set!;
		using EndlessReader reader = new("11\n");

		// Act
		ExtractResult result = Read(set, reader, asynchronous, With(ExtractLimits.Default with { MaxLineChars = 16 }));

		// Assert
		Assert.InRange(reader.Consumed, 3 + 17, 3 + 16 + CHUNK);
		AssertFailed(set, result, ["TX1003 2:0 (Source first)"], Stats(1, 0, 1, 1, 0));
		Assert.Equal("Input line 2 has more than 16 characters; the limit is 16.", result.Diagnostics[0].Message);
	}

	/// <summary>
	/// A line over a limit is refused by the input limit when what is left of it after the one character counted for the terminator
	/// is not larger than the line limit, and by the line limit otherwise, however the reader delivers its characters.
	/// </summary>
	/// <param name="maxInput">The input limit.</param>
	/// <param name="maxLine">The line limit.</param>
	/// <param name="text">The text.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected input line.</param>
	[Theory]
	[MemberData(nameof(RefusedLines))]
	public void Extract_LineOverALimit_IsRefusedByTheLimitThatItCrossesFirst(int maxInput, int maxLine, string text, string code, int line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(code);
		TextExtractTemplate template = Compile(ANY_LINE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxInputChars = maxInput, MaxLineChars = maxLine });

		// Act & Assert
		foreach (InputForm form in ReaderForms())
		{
			ExtractResult result = RunForm(template, text, form, options);
			AssertFailure(template, result, code, line);
		}
	}

	/// <summary>A text that uses the input limit up exactly has no line after it, so nothing is refused.</summary>
	[Fact]
	public void Extract_TextThatUsesTheInputLimitUp_Passes()
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);

		// Act & Assert
		foreach (InputForm form in ReaderForms())
		{
			ExtractResult result = RunForm(template, "12\r\n", form, With(ExtractLimits.Default with { MaxInputChars = 3 }));
			Assert.True(result.Succeeded, form.ToString());
			Assert.Equal(Stats(1, 0, 1, 1, 0), result.Statistics);
		}
	}

	/// <summary>A terminator that falls on the end of a chunk, a CR LF split over two chunks included, ends one line.</summary>
	/// <param name="padding">The length of the first line.</param>
	/// <param name="terminator">The terminator.</param>
	[Theory]
	[MemberData(nameof(ChunkBoundaries))]
	public void Extract_TerminatorAtTheEndOfAChunk_EndsOneLine(int padding, string terminator)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(terminator);
		TextExtractTemplate template = Compile(ANY_LINE);
		string text = new string('a', padding) + terminator + "b" + terminator + terminator + "c";
		using CountingReader synchronous = new(text, int.MaxValue);
		using CountingReader asynchronous = new(text, int.MaxValue);

		// Act
		ExtractResult result = template.Extract(synchronous);
		ExtractResult fromAsync = RunAsync(template, asynchronous);

		// Assert
		Assert.Equal(Stats(4, 0, 4, 3, 0), result.Statistics);
		Assert.Equal(padding, result.Records[0]["L"].Text.Length);
		Assert.Equal("b", result.Records[1]["L"].Text);
		Assert.Equal("c", result.Records[2]["L"].Text);
		AssertSameResult(result, fromAsync);
	}

	/// <summary>A line longer than a chunk is put together from its pieces, and no read asks for more than a chunk.</summary>
	/// <param name="delivery">The largest number of characters one read hands out.</param>
	[Theory]
	[InlineData(7)]
	[InlineData(int.MaxValue)]
	public void Extract_LineLongerThanAChunk_IsPutTogether(int delivery)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		string first = string.Concat(Enumerable.Range(0, 3000).Select(static index => Inv(index) + " "));
		using CountingReader reader = new(first + "\nz\n", delivery);

		// Act
		ExtractResult result = template.Extract(reader);

		// Assert
		Assert.True(first.Length > 2 * CHUNK);
		Assert.True(result.Succeeded);
		Assert.Equal(first, result.Records[0]["L"].Text);
		Assert.Equal("z", result.Records[1]["L"].Text);
		Assert.InRange(reader.LargestRequest, 1, CHUNK);
	}

	/// <summary>A limit larger than a chunk holds: a line of exactly the limit passes and one character more fails.</summary>
	[Fact]
	public void Extract_LimitLargerThanAChunk_IsExact()
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = 10_000 });

		// Act
		using StringReader atLimit = new(new string('a', 10_000) + "\n");
		using StringReader beyond = new(new string('a', 10_001) + "\n");
		ExtractResult passed = template.Extract(atLimit, options);
		ExtractResult failed = template.Extract(beyond, options);

		// Assert
		Assert.True(passed.Succeeded);
		Assert.Equal(10_000, Assert.Single(passed.Records)["L"].Text.Length);
		AssertFailure(template, failed, "TX1003", 1, "Input line 1 has more than 10000 characters; the limit is 10000.");
	}

	/// <summary>The reader is consumed at most one chunk past the line that ends reading.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_StopRule_ConsumesAtMostOneChunkPastItsLine(bool asynchronous)
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield L `.*`\nstate Start\n  match `end` then stop\n  match `{{L}}` then emit\n");
		string text = "end\n" + new string('a', 20_000) + "\n";
		using CountingReader reader = new(text, int.MaxValue);

		// Act
		ExtractResult result = Read(template, reader, asynchronous);

		// Assert
		Assert.True(result.Succeeded);
		Assert.InRange(reader.Consumed, 4, 4 + CHUNK);
	}

	/// <summary>A reader that gives characters is read through them to its end and is never asked for a line.</summary>
	[Fact]
	public void Extract_Reader_NeverCallsReadLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		using CountingReader reader = new("a\nb\n", int.MaxValue);

		// Act
		ExtractResult result = template.Extract(reader);

		// Assert
		Assert.Equal(2, result.Records.Count);
	}

	/// <summary>The asynchronous form of a template reads through <c>ReadAsync(Memory{char}, CancellationToken)</c> and hands it its token.</summary>
	[Fact]
	public async Task ExtractAsync_Reader_IsReadThroughReadAsyncWithTheToken()
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		using CancellationTokenSource source = new();
		using AsyncOnlyReader reader = new("a\nb\n");

		// Act
		ExtractResult result = await template.ExtractAsync(reader, null, source.Token);

		// Assert
		Assert.Equal(2, result.Records.Count);
		Assert.NotEmpty(reader.Tokens);
		Assert.All(reader.Tokens, token => Assert.Equal(source.Token, token));
	}

	/// <summary>A surrogate pair that falls across the end of the first chunk stays whole.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_SurrogatePairAcrossTheEndOfAChunk_StaysWhole(bool asynchronous)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		string first = new string('a', CHUNK - 1) + "\uD83D\uDE00z";
		using CountingReader reader = new(first + "\nb\n", int.MaxValue);

		// Act
		ExtractResult result = Read(template, reader, asynchronous);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(2, result.Records.Count);
		Assert.Equal(first, result.Records[0]["L"].Text);
		Assert.Equal("b", result.Records[1]["L"].Text);
	}

	/// <summary>A reader with no text succeeds with no record, as the empty text does, whichever way it reads.</summary>
	/// <param name="asynchronous">Whether the asynchronous form is used.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Extract_EmptyReader_GivesTheResultOfTheEmptyText(bool asynchronous)
	{
		// Arrange
		TextExtractTemplate template = Compile(ANY_LINE);
		TemplateSet set = TemplateSet.Create("set", [Compile(KEYED_ID), Compile(KEYED_ID_TAG)], ["first", "second"]).Set!;
		using StringReader text = new(string.Empty);
		using LineOnlyReader lines = new();
		using CountingReader characters = new(string.Empty, int.MaxValue);
		TextReader[] readers = [TextReader.Null, text, lines, characters];

		// Act & Assert
		foreach (TextReader reader in readers)
		{
			ExtractResult result = Read(template, reader, asynchronous);
			Assert.True(result.Succeeded);
			Assert.Empty(result.Records);
			AssertSameResult(template.Extract(string.Empty), result);
			AssertSameResult(set.Extract(string.Empty), Read(set, reader, asynchronous));
		}
	}

	/// <summary>A line source can be disposed twice, and disposing it leaves the reader open.</summary>
	[Fact]
	public void Dispose_Twice_IsAcceptedAndLeavesTheReaderOpen()
	{
		// Arrange
		using StringReader reader = new("a\nb\n");
		using BoundedLineSource source = new(reader, ExtractLimits.Default);

		// Act
		source.Dispose();
		Exception? second = Record.Exception(source.Dispose);

		// Assert
		Assert.Null(second);
		Assert.Equal("a", reader.ReadLine());
	}
}
