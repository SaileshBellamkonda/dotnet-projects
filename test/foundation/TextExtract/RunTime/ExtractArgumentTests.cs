// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the arguments and the reader handling of <c>Extract</c> and <c>ExtractAsync</c> (sections 8.5 and 8.9): null arguments, the
/// interface, the span form, and how far a reader is read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class ExtractArgumentTests
{
	private const string STOPPING = "textextract 1\n\nfield N `\\d+`\n\nstate Start\n  match `n\\s+{{N}}` then emit\n  match `v\\s+{{N}}`\n  match `end` then stop\n";

	private const string FINISHING = "textextract 1\n\nfield N `\\d+`\n\nstate Start\n  match `n\\s+{{N}}` then emit\n  match `v\\s+{{N}}`\n  match `end` then finish\n";

	private const string NUMBERS = "textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n";

	/// <summary>A null text throws <see cref="ArgumentNullException"/> naming the parameter.</summary>
	[Fact]
	public void Extract_NullString_ThrowsArgumentNullException()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => template.Extract((string)null!));

		// Assert
		Assert.Equal("text", exception.ParamName);
	}

	/// <summary>A null reader throws <see cref="ArgumentNullException"/> naming the parameter.</summary>
	[Fact]
	public void Extract_NullReader_ThrowsArgumentNullException()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => template.Extract((TextReader)null!));

		// Assert
		Assert.Equal("reader", exception.ParamName);
	}

	/// <summary>A null reader makes <c>ExtractAsync</c> fail with <see cref="ArgumentNullException"/>.</summary>
	[Fact]
	public async Task ExtractAsync_NullReader_ThrowsArgumentNullException()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(() => template.ExtractAsync(null!));

		// Assert
		Assert.Equal("reader", exception.ParamName);
	}

	/// <summary>The template is an <see cref="IExtractor"/> and gives the same results through the interface.</summary>
	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The test is about the interface.")]
	[Fact]
	public void IExtractor_OfATemplate_GivesTheSameResultsAsTheTemplate()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		IExtractor extractor = template;
		const string TEXT = "1\nx\n2\n";

		// Act
		ExtractResult direct = template.Extract(TEXT);
		ExtractResult viaString = extractor.Extract(TEXT);
		ExtractResult viaSpan = extractor.Extract(TEXT.AsSpan());
		ExtractResult viaReader;
		using (StringReader reader = new(TEXT))
		{
			viaReader = extractor.Extract(reader);
		}

		// Assert
		Assert.Equal(template.FieldNames.ToArray(), extractor.FieldNames.ToArray());
		AssertSameResult(direct, viaString);
		AssertSameResult(direct, viaSpan);
		AssertSameResult(direct, viaReader);
	}

	/// <summary>The asynchronous form of the <see cref="IExtractor"/> gives the same result as the template.</summary>
	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The test is about the interface.")]
	[Fact]
	public async Task IExtractor_ExtractAsync_GivesTheSameResultAsTheTemplate()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		IExtractor extractor = template;
		const string TEXT = "1\nx\n2\n";
		ExtractResult direct = template.Extract(TEXT);
		using StringReader reader = new(TEXT);

		// Act
		ExtractResult viaAsync = await extractor.ExtractAsync(reader);

		// Assert
		AssertSameResult(direct, viaAsync);
	}

	/// <summary>The span form copies the text once: changing the buffer afterwards does not change the result.</summary>
	[Fact]
	public void Extract_SpanThatIsOverwrittenAfterwards_ResultIsUnchanged()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		char[] buffer = "12\n34\n".ToCharArray();

		// Act
		ExtractResult result = template.Extract(buffer.AsSpan());
		Array.Fill(buffer, 'z');

		// Assert
		Assert.Equal(["""{"N": "12"}""", """{"N": "34"}"""], Render(result));
	}

	/// <summary>A span over a part of a larger buffer is extracted as that part alone.</summary>
	[Fact]
	public void Extract_SliceOfALargerBuffer_ExtractsOnlyTheSlice()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		string whole = "9\n12\n34\n9\n";

		// Act
		ExtractResult result = template.Extract(whole.AsSpan(2, 6));

		// Assert
		Assert.Equal(["""{"N": "12"}""", """{"N": "34"}"""], Render(result));
		Assert.Equal(Stats(2, 0, 2, 2, 0), result.Statistics);
	}

	/// <summary>An empty span is an empty text.</summary>
	[Fact]
	public void Extract_EmptySpan_IsAnEmptyText()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ExtractResult result = template.Extract(ReadOnlySpan<char>.Empty);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>The synchronous reader overload does not dispose the reader.</summary>
	[Fact]
	public void Extract_Reader_IsNotDisposed()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using ObservedReader reader = new("1\n2\n");

		// Act
		_ = template.Extract(reader);

		// Assert
		Assert.False(reader.IsDisposed);
	}

	/// <summary>The asynchronous reader overload does not dispose the reader.</summary>
	[Fact]
	public async Task ExtractAsync_Reader_IsNotDisposed()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using ObservedReader reader = new("1\n2\n");

		// Act
		_ = await template.ExtractAsync(reader);

		// Assert
		Assert.False(reader.IsDisposed);
	}

	/// <summary>The reader is read to its end when nothing stops the run.</summary>
	[Fact]
	public void Extract_ReaderRunToTheEnd_IsReadToTheEnd()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using ObservedReader reader = new("1\n2\n3\n");

		// Act
		ExtractResult result = template.Extract(reader);

		// Assert
		Assert.Equal(3, result.Records.Count);
		Assert.Equal(3, reader.LinesReturned);
		Assert.Equal(-1, reader.Peek());
	}

	/// <summary><c>stop</c> ends the reading: the lines after it stay in the reader.</summary>
	[Fact]
	public void Extract_ReaderWithStop_LeavesTheRestUnread()
	{
		// Arrange
		TextExtractTemplate template = Compile(STOPPING);
		using ObservedReader reader = new("n 1\nv 2\nend\nn 3\n");

		// Act
		ExtractResult result = template.Extract(reader);

		// Assert
		Assert.Equal(["""{"N": "1"}"""], Render(result));
		Assert.Equal(3, reader.LinesReturned);
		Assert.Equal("n 3\n", reader.ReadToEnd());
	}

	/// <summary><c>finish</c> ends the reading: the lines after it stay in the reader.</summary>
	[Fact]
	public void Extract_ReaderWithFinish_LeavesTheRestUnread()
	{
		// Arrange
		TextExtractTemplate template = Compile(FINISHING);
		using ObservedReader reader = new("n 1\nv 2\nend\nn 3\n");

		// Act
		ExtractResult result = template.Extract(reader);

		// Assert
		Assert.Equal(["""{"N": "1"}""", """{"N": "2"}"""], Render(result));
		Assert.Equal(3, reader.LinesReturned);
		Assert.Equal("n 3\n", reader.ReadToEnd());
	}

	/// <summary>The asynchronous reader form stops at the same line.</summary>
	[Fact]
	public async Task ExtractAsync_ReaderWithStop_LeavesTheRestUnread()
	{
		// Arrange
		TextExtractTemplate template = Compile(STOPPING);
		using ObservedReader reader = new("n 1\nv 2\nend\nn 3\n");

		// Act
		ExtractResult result = await template.ExtractAsync(reader);

		// Assert
		Assert.Equal(["""{"N": "1"}"""], Render(result));
		Assert.Equal(3, reader.LinesReturned);
		Assert.Equal("n 3\n", await reader.ReadToEndAsync());
	}

	/// <summary>The asynchronous form gives the same result as the synchronous one, including the diagnostics of a failure.</summary>
	[Fact]
	public async Task ExtractAsync_FailingRun_GivesTheSameResultAsTheSynchronousForm()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n  match `.` then abort \"no\"\n");
		const string TEXT = "1\n2\nx\n3\n";
		ExtractResult expected = template.Extract(TEXT);
		using StringReader reader = new(TEXT);

		// Act
		ExtractResult actual = await template.ExtractAsync(reader);

		// Assert
		AssertSameResult(expected, actual);
		AssertFailure(template, actual, "TX1001", 3);
	}

	/// <summary>A reader that returns an empty line then end of input gives one empty line.</summary>
	[Fact]
	public void Extract_ReaderWithEmptyLines_CountsThem()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield L `.*`\nstate Start\n  match `{{L}}`\n");
		using StringReader reader = new("\n\n\n");

		// Act
		ExtractResult result = template.Extract(reader);

		// Assert
		Assert.Equal(3, result.Statistics.LinesRead);
		Assert.Equal(3, result.Statistics.RuleMatches);
	}

	/// <summary>An empty reader is an empty text.</summary>
	[Fact]
	public void Extract_EmptyReader_IsAnEmptyText()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using StringReader reader = new(string.Empty);

		// Act
		ExtractResult result = template.Extract(reader);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Equal(Stats(0, 0, 0, 0, 0), result.Statistics);
	}

	/// <summary>An empty reader is an empty text for the asynchronous form too.</summary>
	[Fact]
	public async Task ExtractAsync_EmptyReader_IsAnEmptyText()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using StringReader reader = new(string.Empty);

		// Act
		ExtractResult result = await template.ExtractAsync(reader);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Equal(Stats(0, 0, 0, 0, 0), result.Statistics);
	}
}
