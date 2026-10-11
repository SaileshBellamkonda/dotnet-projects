// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of cancellation (sections 7.5 and 8.9): the token is observed before the first line and after every 64th line read, and
/// cancellation is an <see cref="OperationCanceledException"/>, never a diagnostic and never a partial result.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class CancellationTests
{
	private const string NUMBERS = "textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n";

	private const int TOTAL_LINES = 5000;

	/// <summary>Cases of a cancellation requested while a line is read: the line, and the check at which it is reported.</summary>
	public static TheoryData<int, int> CancellationPoints => new()
	{
		{ 1, 64 },
		{ 2, 64 },
		{ 63, 64 },
		{ 64, 64 },
		{ 65, 128 },
		{ 127, 128 },
		{ 128, 128 },
		{ 129, 192 },
		{ 500, 512 },
		{ 3500, 3520 },
	};

	private static string ManyLines(int count)
	{
		StringBuilder builder = new();
		for (int i = 1; i <= count; i++)
		{
			builder.Append(Inv(i)).Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>A token that is already cancelled stops a string run with <see cref="OperationCanceledException"/>.</summary>
	[Fact]
	public void Extract_AlreadyCancelledTokenWithString_ThrowsOperationCanceled()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		source.Cancel();

		// Act & Assert
		Assert.ThrowsAny<OperationCanceledException>(() => template.Extract("1\n2\n", null, source.Token));
	}

	/// <summary>A token that is already cancelled stops a span run.</summary>
	[Fact]
	public void Extract_AlreadyCancelledTokenWithSpan_ThrowsOperationCanceled()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		source.Cancel();

		// Act & Assert
		Assert.ThrowsAny<OperationCanceledException>(() => template.Extract("1\n2\n".AsSpan(), null, source.Token));
	}

	/// <summary>A token that is already cancelled stops a reader run.</summary>
	[Fact]
	public void Extract_AlreadyCancelledTokenWithReader_ThrowsOperationCanceled()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		source.Cancel();
		using StringReader reader = new("1\n2\n");

		// Act & Assert
		Assert.ThrowsAny<OperationCanceledException>(() => template.Extract(reader, null, source.Token));
	}

	/// <summary>A token that is already cancelled makes <c>ExtractAsync</c> return a task that completes as canceled.</summary>
	[Fact]
	public async Task ExtractAsync_AlreadyCancelledToken_TaskCompletesAsCanceled()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		await source.CancelAsync();
		StringReader reader = new("1\n2\n");
		try
		{
			// Act
			Task<ExtractResult> task = template.ExtractAsync(reader, null, source.Token);

			// Assert
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
			Assert.True(task.IsCanceled);
		}
		finally
		{
			reader.Dispose();
		}
	}

	/// <summary>A cancellation requested while line <c>k</c> is read is reported after the next multiple of 64 lines, and no later line is read.</summary>
	/// <param name="cancelAt">The line during whose reading the cancellation is requested.</param>
	/// <param name="checkpoint">The smallest multiple of 64 that is at least that line.</param>
	[Theory]
	[MemberData(nameof(CancellationPoints))]
	public void Extract_CancelledWhileReadingALine_ThrowsByTheNextCheck(int cancelAt, int checkpoint)
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		using ObservedReader reader = new(
			ManyLines(TOTAL_LINES),
			count =>
			{
				if (count == cancelAt)
				{
					source.Cancel();
				}
			});

		// Act & Assert
		Assert.ThrowsAny<OperationCanceledException>(() => template.Extract(reader, null, source.Token));
		Assert.Equal(checkpoint, reader.LinesReturned);
	}

	/// <summary>The same through <c>ExtractAsync</c>, whose task completes as canceled.</summary>
	/// <param name="cancelAt">The line during whose reading the cancellation is requested.</param>
	/// <param name="checkpoint">The smallest multiple of 64 that is at least that line.</param>
	[Theory]
	[MemberData(nameof(CancellationPoints))]
	public async Task ExtractAsync_CancelledWhileReadingALine_TaskCompletesAsCanceledByTheNextCheck(int cancelAt, int checkpoint)
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		ObservedReader reader = new(
			ManyLines(TOTAL_LINES),
			count =>
			{
				if (count == cancelAt)
				{
					source.Cancel();
				}
			});
		try
		{
			// Act
			Task<ExtractResult> task = template.ExtractAsync(reader, null, source.Token);

			// Assert
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
			Assert.True(task.IsCanceled);
			Assert.Equal(checkpoint, reader.LinesReturned);
		}
		finally
		{
			reader.Dispose();
		}
	}

	/// <summary>An extraction that ends before the next check completes normally, although the token was cancelled meanwhile.</summary>
	/// <param name="totalLines">The number of lines.</param>
	/// <param name="cancelAt">The line during whose reading the cancellation is requested.</param>
	[Theory]
	[InlineData(10, 5)]
	[InlineData(10, 2)]
	[InlineData(63, 40)]
	[InlineData(63, 2)]
	[InlineData(127, 100)]
	public void Extract_EndingBeforeTheNextCheck_CompletesNormally(int totalLines, int cancelAt)
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		using ObservedReader reader = new(
			ManyLines(totalLines),
			count =>
			{
				if (count == cancelAt)
				{
					source.Cancel();
				}
			});

		// Act
		ExtractResult result = template.Extract(reader, null, source.Token);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(totalLines, result.Records.Count);
		Assert.Equal(totalLines, result.Statistics.LinesRead);
		Assert.True(source.IsCancellationRequested);
	}

	/// <summary>The asynchronous form also completes normally when the run ends before the next check.</summary>
	[Fact]
	public async Task ExtractAsync_EndingBeforeTheNextCheck_CompletesNormally()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		using ObservedReader reader = new(
			ManyLines(10),
			count =>
			{
				if (count == 5)
				{
					source.Cancel();
				}
			});

		// Act
		ExtractResult result = await template.ExtractAsync(reader, null, source.Token);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(10, result.Records.Count);
	}

	/// <summary>A token that is never cancelled changes nothing, for any number of lines.</summary>
	[Fact]
	public void Extract_TokenThatIsNeverCancelled_ChangesNothing()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		string text = ManyLines(TOTAL_LINES);

		// Act
		ExtractResult withToken = template.Extract(text, null, source.Token);
		ExtractResult withNone = template.Extract(text, null, CancellationToken.None);
		ExtractResult withDefault = template.Extract(text);

		// Assert
		Assert.Equal(TOTAL_LINES, withToken.Records.Count);
		AssertSameResult(withDefault, withToken);
		AssertSameResult(withDefault, withNone);
	}

	/// <summary>A cancelled run returns no result at all: the cancellation is an exception, not a failed result.</summary>
	[Fact]
	public void Extract_Cancelled_ProducesNoResultAndNoDiagnostic()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		using ObservedReader reader = new(ManyLines(TOTAL_LINES), _ => source.Cancel());
		ExtractResult? result = null;

		// Act
		OperationCanceledException exception = Assert.ThrowsAny<OperationCanceledException>(() => result = template.Extract(reader, null, source.Token));

		// Assert
		Assert.Null(result);
		Assert.NotNull(exception);
	}

	/// <summary>The same template runs again normally after a cancelled run.</summary>
	[Fact]
	public void Extract_AfterACancelledRun_TheTemplateStillWorks()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		using CancellationTokenSource source = new();
		source.Cancel();
		Assert.ThrowsAny<OperationCanceledException>(() => template.Extract("1\n", null, source.Token));

		// Act
		ExtractResult result = template.Extract("1\n2\n");

		// Assert
		Assert.Equal(2, result.Records.Count);
	}
}
