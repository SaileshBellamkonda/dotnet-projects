// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class CompositeSessionTranscriptSinkTests
{
	#region Appending

	/// <summary>
	/// Verifies that every member receives every entry, in order, and that the call completes at once, without a timer, when every member answers at once.
	/// </summary>
	[Fact]
	public async Task AppendAsync_GivesEveryMemberEveryEntryInOrder_WithoutATimerWhenTheyAnswerAtOnce()
	{
		// Arrange
		ProbeTranscriptSink first = new();
		ProbeTranscriptSink second = new();
		ISessionTranscript transcript = await OpenAsync(first, second);

		// Act
		ValueTask one = transcript.AppendAsync(Entry("one"), Ct);
		await one;
		await transcript.AppendAsync(Entry("two", TranscriptDirection.Write), Ct);

		// Assert
		Assert.True(one.IsCompletedSuccessfully);
		Assert.Equal(0, _time.LiveTimerCount);
		Assert.Equal([Entry("one"), Entry("two", TranscriptDirection.Write)], first.First.Entries);
		Assert.Equal(first.First.Entries, second.First.Entries);
	}

	/// <summary>
	/// Verifies that the members are appended to concurrently: the second member has the entry before the first has answered, so the waits do not add up.
	/// </summary>
	[Fact]
	public async Task AppendAsync_GivesTheEntryToEveryMemberBeforeWaitingForAny()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink first = new();
		ProbeTranscriptSink second = new();
		ISessionTranscript transcript = await OpenAsync(first, second);
		first.AppendGate = gate.Task;

		// Act
		Task append = transcript.AppendAsync(Entry("one"), Ct).AsTask();

		// Assert
		Assert.False(append.IsCompleted);
		Assert.Equal("one", second.First.TextOf(TranscriptDirection.Read));
		gate.SetResult();
		await append.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		Assert.Equal("one", first.First.TextOf(TranscriptDirection.Read));
		Assert.Empty(_logger.Events);
	}

	/// <summary>
	/// Verifies that a member that throws, synchronously or through its task, is dropped alone: it gets nothing more, the failure is logged once with the step and the type of the exception, the others keep every entry,
	/// the call does not throw, and the composite is not faulted.
	/// </summary>
	/// <param name="gated">Whether the member fails through its task (after waiting) or from the call.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AppendAsync_WhenAMemberThrows_DropsOnlyThatMember(bool gated)
	{
		// Arrange
		ProbeTranscriptSink broken = new();
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(broken, good);
		broken.AppendThrows = static count => count >= 1 ? new IOException("disk /secret/path is full") : null;
		if (gated)
		{
			broken.AppendGate = Task.Delay(1, CancellationToken.None);
		}

		// Act
		await transcript.AppendAsync(Entry("one"), Ct);
		await transcript.AppendAsync(Entry("two"), Ct);
		await transcript.AppendAsync(Entry("three"), Ct);

		// Assert
		Assert.Equal("onetwothree", good.First.TextOf(TranscriptDirection.Read));
		Assert.Equal("one", broken.First.TextOf(TranscriptDirection.Read));
		Assert.Equal(2, broken.First.AppendCalls);
		OnlyLogged(TranscriptFailureCause.Write, "IOException");
		Assert.DoesNotContain("secret", _logger.AllText, StringComparison.Ordinal);
		Assert.False(((ISessionTranscriptFaults)transcript).IsFaulted);
	}

	/// <summary>
	/// Verifies that a member that has not answered at the cut is dropped, that the call completes with the others, that the timeout is logged once, and that the member is not asked again.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenAMemberIsSlow_DropsItAtTheCut_AndCompletesWithTheOthers()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink slow = new();
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(slow, good);
		slow.AppendGate = gate.Task;
		Task append = transcript.AppendAsync(Entry("one"), Ct).AsTask();
		await WaitForTimersAsync(1);

		// Act
		_time.Advance(_cut);
		await append.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();
		await transcript.AppendAsync(Entry("two"), Ct);

		// Assert
		Assert.Equal("onetwo", good.First.TextOf(TranscriptDirection.Read));
		Assert.Equal(1, slow.First.AppendCalls);
		OnlyLogged(TranscriptFailureCause.Write, "TimeoutException");
		Assert.False(((ISessionTranscriptFaults)transcript).IsFaulted);
	}

	/// <summary>
	/// Verifies that the failure that comes later from a member which was dropped at the cut is read and dropped: the runtime never reports it as an unobserved task exception. The test does not read the task itself, since
	/// reading it would hide a missing observer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AppendAsync_WhenTheDroppedMemberFailsLater_TheFailureIsReadAndDropped()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(LATE_APPEND_FAULT);

		// Act
		await DropAMemberThatAppendsAndFailsLaterAsync();
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
		OnlyLogged(TranscriptFailureCause.Write, "TimeoutException");
	}

	// The member is dropped at the cut and then fails. Nothing here may keep the task of the append alive afterwards, so that the runtime can finalize it if nobody read its failure.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task DropAMemberThatAppendsAndFailsLaterAsync()
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink slow = new();
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(slow, good);
		slow.AppendGate = gate.Task;
		slow.AppendThrows = static _ => new IOException(LATE_APPEND_FAULT);
		Task append = transcript.AppendAsync(Entry("one"), Ct).AsTask();
		await WaitForTimersAsync(1);
		_time.Advance(_cut);
		await append.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();
	}

	/// <summary>
	/// Verifies that the cut falls before the bound of the session: a caller that waits for the composite with the bound of the session gets the answer when time reaches the cut, with no help from the later timer.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenAMemberIsSlow_AnswersBeforeTheBoundOfTheSessionEnds()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink slow = new();
		ISessionTranscript transcript = await OpenAsync(slow, new ProbeTranscriptSink());
		slow.AppendGate = gate.Task;

		// Act: the wait of the recorder for the append is a timer of its own, created after the timers of the composite.
		Task bounded = transcript.AppendAsync(Entry("one"), Ct).AsTask().WaitAsync(_limit, _time, Ct);
		await WaitForTimersAsync(2);
		_time.Advance(_cut);
		await bounded.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		Assert.True(bounded.IsCompletedSuccessfully);
		gate.SetResult();
	}

	/// <summary>
	/// Verifies that a member that says through its fault interface that it stopped is dropped without a log of the composite (the member logged the cause itself), and that the others go on.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenAMemberReportsAFault_DropsItWithoutALogOfItsOwn()
	{
		// Arrange
		ProbeTranscriptSink faulting = new() { FaultAfterFirstAppend = true };
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(faulting, good);

		// Act
		await transcript.AppendAsync(Entry("one"), Ct);
		await transcript.AppendAsync(Entry("two"), Ct);

		// Assert
		Assert.Equal("one", faulting.First.TextOf(TranscriptDirection.Read));
		Assert.Equal(1, faulting.First.AppendCalls);
		Assert.Equal("onetwo", good.First.TextOf(TranscriptDirection.Read));
		Assert.Empty(_logger.Events);
		Assert.False(((ISessionTranscriptFaults)transcript).IsFaulted);
	}

	/// <summary>
	/// Verifies that when the last member is dropped the composite reports the fault (the session then ends once, as it does for a single sink), and that it keeps no entry after that.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenNoMemberIsLeft_ReportsFaulted_AndDoesNothingMore()
	{
		// Arrange
		ProbeTranscriptSink first = new() { AppendThrows = static _ => new IOException("first") };
		ProbeTranscriptSink second = new() { FaultAfterFirstAppend = true };
		ISessionTranscript transcript = await OpenAsync(first, second);

		// Act
		await transcript.AppendAsync(Entry("one"), Ct);
		bool faulted = ((ISessionTranscriptFaults)transcript).IsFaulted;
		await transcript.AppendAsync(Entry("two"), Ct);

		// Assert
		Assert.True(faulted);
		Assert.Equal(1, first.First.AppendCalls);
		Assert.Equal(1, second.First.AppendCalls);
		OnlyLogged(TranscriptFailureCause.Write, "IOException");
	}

	/// <summary>
	/// Verifies that a caller that cancels while a member waits gets the cancellation, and that no member is dropped for it: the next entry reaches every member.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenTheCallerCancels_ThrowsTheCancellation_AndKeepsTheMembers()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink first = new();
		ProbeTranscriptSink second = new();
		ISessionTranscript transcript = await OpenAsync(first, second);
		first.AppendGate = gate.Task;
		using CancellationTokenSource cancel = new();
		Task append = transcript.AppendAsync(Entry("one"), cancel.Token).AsTask();
		await WaitForTimersAsync(1);

		// Act
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => append);
		gate.SetResult();
		first.AppendGate = null;
		await transcript.AppendAsync(Entry("two"), Ct);

		// Assert: the member that was cancelled with the caller did not keep the entry, but it is still in and gets the next one.
		Assert.Empty(_logger.Events);
		Assert.Equal("onetwo", second.First.TextOf(TranscriptDirection.Read));
		Assert.Equal("two", first.First.TextOf(TranscriptDirection.Read));
	}

	/// <summary>
	/// Verifies that a member that throws the cancellation of the caller is not dropped for it, and that a token that was cancelled before the call reaches no member.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WithACancelledToken_ThrowsTheCancellation_AndTouchesNoMember()
	{
		// Arrange
		ProbeTranscriptSink member = new() { ObservesCancellation = true };
		ISessionTranscript transcript = await OpenAsync(member, new ProbeTranscriptSink());
		using CancellationTokenSource cancel = new();
		await cancel.CancelAsync();

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transcript.AppendAsync(Entry("one"), cancel.Token));
		Assert.Equal(0, member.First.AppendCalls);
		await transcript.AppendAsync(Entry("two"), Ct);
		Assert.Equal("two", member.First.TextOf(TranscriptDirection.Read));
		Assert.Empty(_logger.Events);
	}

	/// <summary>
	/// Verifies that a member that honours a token that is cancelled while the member runs and throws for it is not dropped: the cancellation reaches the caller.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenAMemberThrowsTheCancellationOfTheCaller_ThrowsIt_AndKeepsTheMember()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		ProbeTranscriptSink member = new();
		ISessionTranscript transcript = await OpenAsync(member, new ProbeTranscriptSink());
		member.AppendThrows = _ =>
		{
			cancel.Cancel();
			return new OperationCanceledException(cancel.Token);
		};

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transcript.AppendAsync(Entry("one"), cancel.Token));
		Assert.Empty(_logger.Events);
		member.AppendThrows = null;
		await transcript.AppendAsync(Entry("two"), Ct);
		Assert.Equal("two", member.First.TextOf(TranscriptDirection.Read));
	}

	/// <summary>
	/// Verifies that entries from several threads are serialized: every member sees them in one and the same order.
	/// </summary>
	[Fact]
	public async Task AppendAsync_FromSeveralThreads_GivesEveryMemberTheSameOrder()
	{
		// Arrange
		ProbeTranscriptSink first = new();
		ProbeTranscriptSink second = new();
		ISessionTranscript transcript = await OpenAsync(first, second);

		// Act
		await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(
			async () =>
			{
				for (int number = 0; number < 25; number++)
				{
					await transcript.AppendAsync(Entry($"w{worker}-{number}"), CancellationToken.None);
				}
			},
			Ct)));

		// Assert
		Assert.Equal(200, first.First.Entries.Count);
		Assert.Equal(first.First.Entries, second.First.Entries);
	}

	/// <summary>
	/// Verifies that a member that fails while the composite waits for it (after it has been asked and before the cut) is dropped with the type of its own exception, not as a timeout.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenAMemberFailsWhileTheCompositeWaits_DropsItWithItsOwnExceptionType()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink failing = new();
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(failing, good);
		failing.AppendGate = gate.Task;
		failing.AppendThrows = static _ => new IOException("the store failed");
		Task append = transcript.AppendAsync(Entry("one"), Ct).AsTask();
		await WaitForTimersAsync(1);

		// Act
		gate.SetResult();
		await append.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		OnlyLogged(TranscriptFailureCause.Write, "IOException");
		Assert.Equal("one", good.First.TextOf(TranscriptDirection.Read));
	}

	/// <summary>
	/// Verifies that a member whose call ends canceled, without the caller having canceled, has failed: it is dropped and logged as a cancellation.
	/// </summary>
	[Fact]
	public async Task AppendAsync_WhenAMemberEndsCanceledWithoutTheCaller_DropsIt()
	{
		// Arrange
		ProbeTranscriptSink canceled = new();
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(canceled, good);
		canceled.AppendGate = Task.FromCanceled(new CancellationToken(canceled: true));

		// Act
		await transcript.AppendAsync(Entry("one"), Ct);
		await transcript.AppendAsync(Entry("two"), Ct);

		// Assert
		OnlyLogged(TranscriptFailureCause.Write, "OperationCanceledException");
		Assert.Equal("onetwo", good.First.TextOf(TranscriptDirection.Read));
		Assert.Equal(1, canceled.First.AppendCalls);
	}

	#endregion
}
