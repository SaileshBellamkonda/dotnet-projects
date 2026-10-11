// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Sets;

/// <summary>
/// Tests of cancellation through a template set (sections 7.5 and 8.9): the token is observed while a reader is read and by each
/// template, cancellation is an <see cref="OperationCanceledException"/> and never a partial result, and a set of one template
/// observes the token exactly as the template does. A set of several templates observes it at the same interval of lines while it
/// buffers the reader.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class SetCancellationTests
{
	private const int TOTAL_LINES = 5000;

	/// <summary>Cases for a set of one template: the line during whose reading the token is cancelled, and the check at which the template reports it.</summary>
	public static TheoryData<int, int> CancellationPoints => new()
	{
		{ 1, 64 },
		{ 64, 64 },
		{ 65, 128 },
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

	private static TemplateSet CreateSet(params IReadOnlyList<string> templates)
	{
		TextExtractTemplate[] compiled = [.. templates.Select(static text => Compile(text))];
		TemplateSetResult created = TemplateSet.Create("set", compiled);
		Assert.True(created.Succeeded);
		return created.Set!;
	}

	/// <summary>A token that is already cancelled stops a string, a span and a reader run of a set with <see cref="OperationCanceledException"/>.</summary>
	/// <param name="templateCount">The number of templates of the set.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Extract_AlreadyCancelledToken_ThrowsOperationCanceled(int templateCount)
	{
		// Arrange
		TemplateSet set = templateCount == 1 ? CreateSet(KEYED_ID) : CreateSet(KEYED_ID, KEYED_ID_TAG);
		using CancellationTokenSource source = new();
		source.Cancel();

		// Act & Assert
		Assert.ThrowsAny<OperationCanceledException>(() => set.Extract("1\n2\n", null, source.Token));
		Assert.ThrowsAny<OperationCanceledException>(() => set.Extract("1\n2\n".AsSpan(), null, source.Token));
		using StringReader reader = new("1\n2\n");
		Assert.ThrowsAny<OperationCanceledException>(() => set.Extract(reader, null, source.Token));
	}

	/// <summary>A token that is already cancelled makes <c>ExtractAsync</c> return a task that completes as canceled.</summary>
	/// <param name="templateCount">The number of templates of the set.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task ExtractAsync_AlreadyCancelledToken_TaskCompletesAsCanceled(int templateCount)
	{
		// Arrange
		TemplateSet set = templateCount == 1 ? CreateSet(KEYED_ID) : CreateSet(KEYED_ID, KEYED_ID_TAG);
		using CancellationTokenSource source = new();
		await source.CancelAsync();
		StringReader reader = new("1\n2\n");
		try
		{
			// Act
			Task<ExtractResult> task = set.ExtractAsync(reader, null, source.Token);

			// Assert
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
			Assert.True(task.IsCanceled);
		}
		finally
		{
			reader.Dispose();
		}
	}

	/// <summary>A cancellation requested from inside the reader while a set of several templates reads it ends the run with the exception, never with a result.</summary>
	/// <param name="cancelAt">The line during whose reading the token is cancelled.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(10)]
	[InlineData(2500)]
	[InlineData(TOTAL_LINES)]
	public void Extract_SeveralTemplates_CancelledWhileTheReaderIsRead_ThrowsOperationCanceled(int cancelAt)
	{
		// Arrange
		TemplateSet set = CreateSet(KEYED_ID, KEYED_ID_TAG);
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
		Assert.ThrowsAny<OperationCanceledException>(() => set.Extract(reader, null, source.Token));
		Assert.True(reader.LinesReturned >= cancelAt);
	}

	/// <summary>The same through <c>ExtractAsync</c>, whose task completes as canceled.</summary>
	/// <param name="cancelAt">The line during whose reading the token is cancelled.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(10)]
	[InlineData(2500)]
	[InlineData(TOTAL_LINES)]
	public async Task ExtractAsync_SeveralTemplates_CancelledWhileTheReaderIsRead_TaskCompletesAsCanceled(int cancelAt)
	{
		// Arrange
		TemplateSet set = CreateSet(KEYED_ID, KEYED_ID_TAG);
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
			Task<ExtractResult> task = set.ExtractAsync(reader, null, source.Token);

			// Assert
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
			Assert.True(task.IsCanceled);
			Assert.True(reader.LinesReturned >= cancelAt);
		}
		finally
		{
			reader.Dispose();
		}
	}

	/// <summary>A set of several templates observes the token after the next multiple of 64 lines while it reads the reader, and reads no later line.</summary>
	/// <param name="cancelAt">The line during whose reading the token is cancelled.</param>
	/// <param name="checkpoint">The smallest multiple of 64 that is at least that line.</param>
	[Theory]
	[MemberData(nameof(CancellationPoints))]
	public void Extract_SeveralTemplates_CancelledWhileTheReaderIsRead_StopsAtTheNextCheck(int cancelAt, int checkpoint)
	{
		// Arrange
		TemplateSet set = CreateSet(KEYED_ID, KEYED_ID_TAG);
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
		Assert.ThrowsAny<OperationCanceledException>(() => set.Extract(reader, null, source.Token));
		Assert.Equal(checkpoint, reader.LinesReturned);
	}

	/// <summary>The same through <c>ExtractAsync</c>.</summary>
	/// <param name="cancelAt">The line during whose reading the token is cancelled.</param>
	/// <param name="checkpoint">The smallest multiple of 64 that is at least that line.</param>
	[Theory]
	[MemberData(nameof(CancellationPoints))]
	public async Task ExtractAsync_SeveralTemplates_CancelledWhileTheReaderIsRead_StopsAtTheNextCheck(int cancelAt, int checkpoint)
	{
		// Arrange
		TemplateSet set = CreateSet(KEYED_ID, KEYED_ID_TAG);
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
			Task<ExtractResult> task = set.ExtractAsync(reader, null, source.Token);

			// Assert
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
			Assert.Equal(checkpoint, reader.LinesReturned);
		}
		finally
		{
			reader.Dispose();
		}
	}

	/// <summary>A set of one template observes the token exactly as the template: after the next multiple of 64 lines read.</summary>
	/// <param name="cancelAt">The line during whose reading the token is cancelled.</param>
	/// <param name="checkpoint">The smallest multiple of 64 that is at least that line.</param>
	[Theory]
	[MemberData(nameof(CancellationPoints))]
	public void Extract_SetOfOneTemplate_CancelledWhileReadingALine_ThrowsByTheNextCheck(int cancelAt, int checkpoint)
	{
		// Arrange
		TemplateSet set = CreateSet(KEYED_ID);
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
		Assert.ThrowsAny<OperationCanceledException>(() => set.Extract(reader, null, source.Token));
		Assert.Equal(checkpoint, reader.LinesReturned);
	}

	/// <summary>A cancellation after the last line of a short text is never observed: the set completes normally.</summary>
	[Fact]
	public void Extract_SetOfOneTemplate_EndingBeforeTheNextCheck_CompletesNormally()
	{
		// Arrange
		TemplateSet set = CreateSet(KEYED_ID);
		using CancellationTokenSource source = new();
		using ObservedReader reader = new(
			ManyLines(63),
			count =>
			{
				if (count == 50)
				{
					source.Cancel();
				}
			});

		// Act
		ExtractResult result = set.Extract(reader, null, source.Token);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(63, result.Records.Count);
	}

	/// <summary>A token that is never cancelled changes nothing, and a set that was cancelled once still works.</summary>
	[Fact]
	public void Extract_AfterACancelledRun_TheSetStillWorks()
	{
		// Arrange
		TemplateSet set = CreateSet(KEYED_ID, KEYED_ID_TAG);
		using CancellationTokenSource cancelled = new();
		cancelled.Cancel();
		using CancellationTokenSource live = new();
		string text = ManyLines(3000);
		ExtractResult expected = set.Extract(text);

		// Act
		Assert.ThrowsAny<OperationCanceledException>(() => set.Extract(text, null, cancelled.Token));
		ExtractResult again = set.Extract(text, null, live.Token);

		// Assert
		AssertSameResult(expected, again);
		Assert.Equal(3000, again.Records.Count);
	}

	/// <summary>Cancellation is an exception, not a diagnostic: nothing of a cancelled run is returned.</summary>
	[Fact]
	public void Extract_Cancelled_ProducesNoResultAndNoDiagnostic()
	{
		// Arrange
		TemplateSet set = CreateSet(KEYED_ID, KEYED_ID_TAG);
		using CancellationTokenSource source = new();
		source.Cancel();
		ExtractResult? result = null;

		// Act
		Assert.ThrowsAny<OperationCanceledException>(() => result = set.Extract("1\n", null, source.Token));

		// Assert
		Assert.Null(result);
	}
}
