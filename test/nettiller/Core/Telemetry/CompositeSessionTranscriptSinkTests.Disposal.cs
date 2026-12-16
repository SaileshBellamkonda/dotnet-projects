// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Telemetry;

public sealed partial class CompositeSessionTranscriptSinkTests
{
	#region Disposal

	/// <summary>
	/// Verifies that disposing the composite disposes every member once, the dropped ones too, that a second disposal does nothing, and that an entry appended afterwards does nothing.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_DisposesEveryMemberOnce_AndLaterCallsDoNothing()
	{
		// Arrange
		ProbeTranscriptSink dropped = new() { AppendThrows = static _ => new IOException("x") };
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(dropped, good);
		await transcript.AppendAsync(Entry("one"), Ct);

		// Act
		await transcript.DisposeAsync();
		await transcript.DisposeAsync();
		await transcript.AppendAsync(Entry("late"), Ct);

		// Assert
		Assert.Equal(1, dropped.First.Disposals);
		Assert.Equal(1, good.First.Disposals);
		Assert.Equal("one", good.First.TextOf(TranscriptDirection.Read));
	}

	/// <summary>
	/// Verifies that a member whose disposal throws does not keep the others from being disposed, that the failure is logged once, and that the disposal of the composite does not throw.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenAMemberThrows_DisposesTheOthers_AndDoesNotThrow()
	{
		// Arrange
		ProbeTranscriptSink broken = new();
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(broken, good);
		broken.DisposeThrows = new IOException("flush /secret/path failed");

		// Act
		await transcript.DisposeAsync();

		// Assert
		Assert.Equal(1, good.First.Disposals);
		OnlyLogged(TranscriptFailureCause.Close, "IOException");
		Assert.DoesNotContain("secret", _logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a member whose disposal does not finish within the cut is not waited for any more: the disposal of the composite ends at the cut and the timeout is logged.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenAMemberNeverFinishes_EndsAtTheCut()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink slow = new();
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(slow, good);
		slow.DisposeGate = gate.Task;
		Task disposal = transcript.DisposeAsync().AsTask();
		await WaitForTimersAsync(1);

		// Act
		_time.Advance(_cut);
		await disposal.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();

		// Assert
		OnlyLogged(TranscriptFailureCause.Close, "TimeoutException");
		Assert.Equal(1, good.First.Disposals);
	}

	/// <summary>
	/// Verifies that the failure that comes later from a member whose disposal was given up on at the cut is read and dropped: the runtime never reports it as an unobserved task exception. The test does not read the task
	/// itself, since reading it would hide a missing observer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_WhenTheAbandonedMemberFailsLater_TheFailureIsReadAndDropped()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(LATE_DISPOSE_FAULT);

		// Act
		await GiveUpOnAMemberThatDisposesAndFailsLaterAsync();
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
		OnlyLogged(TranscriptFailureCause.Close, "TimeoutException");
	}

	// The disposal of the member is given up on at the cut and then fails. Nothing here may keep its task alive afterwards, so that the runtime can finalize it if nobody read its failure.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task GiveUpOnAMemberThatDisposesAndFailsLaterAsync()
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink slow = new();
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(slow, good);
		slow.DisposeGate = gate.Task;
		slow.DisposeThrows = new IOException(LATE_DISPOSE_FAULT);
		Task disposal = transcript.DisposeAsync().AsTask();
		await WaitForTimersAsync(1);
		_time.Advance(_cut);
		await disposal.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();
	}

	/// <summary>
	/// Verifies that a member whose disposal throws from the call itself, and not through its task, is handled like any other failure of a member.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenAMemberThrowsFromTheCall_LogsItAndDoesNotThrow()
	{
		// Arrange
		ISessionTranscript transcript = await OpenAsync(new SyncThrowingDisposeSink(), new ProbeTranscriptSink());

		// Act
		await transcript.DisposeAsync();

		// Assert
		OnlyLogged(TranscriptFailureCause.Close, "InvalidOperationException");
	}

	/// <summary>
	/// Verifies that when the caller cancels an open, a transcript that was already opened and cannot be disposed does not hide the cancellation.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheCallerCancelsAndAnOpenedMemberCannotBeDisposed_StillThrowsTheCancellation()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink opened = new() { DisposeThrows = new IOException("flush failed") };
		ProbeTranscriptSink pending = new() { OpenGate = gate.Task };
		using CancellationTokenSource cancel = new();
		Task<ISessionTranscript> opening = Composite(opened, pending).OpenAsync(Session, cancel.Token).AsTask();

		// Act
		await cancel.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await opening);
		Assert.Equal(1, opened.First.Disposals);
		gate.SetResult();
	}

	/// <summary>
	/// Verifies that when the caller cancels an open, an opened member whose disposal never finishes does not hold the cancellation back: the disposal is given up on at the cut, the cancellation reaches the caller, and the
	/// timeout is logged as the failure of a close.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheCallerCancelsAndAnOpenedMemberNeverFinishesDisposing_ThrowsTheCancellationAtTheCut()
	{
		// Arrange
		TaskCompletionSource closeGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource openGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink opened = new() { DisposeGate = closeGate.Task };
		ProbeTranscriptSink pending = new() { OpenGate = openGate.Task };
		using CancellationTokenSource cancel = new();
		Task<ISessionTranscript> opening = Composite(opened, pending).OpenAsync(Session, cancel.Token).AsTask();

		// Act
		await cancel.CancelAsync();
		await WaitForAsync(() => opened.Transcripts.Count == 1 && opened.First.Disposals == 1);
		await _time.AdvanceUntilCompletedAsync(opening, _cut, maxSteps: 2000);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await opening.WaitAsync(TimeSpan.FromSeconds(10), Ct));
		OnlyLogged(TranscriptFailureCause.Close, "TimeoutException");
		closeGate.SetResult();
		openGate.SetResult();
	}

	/// <summary>
	/// Verifies that when the caller cancels an open, the disposal of the opened members does not delay the close of a member that is still opening: it is disposed as soon as it has opened, while the disposal of the first member
	/// has not finished.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheCallerCancels_ClosesAMemberThatIsStillOpeningWithoutWaitingForTheOthers()
	{
		// Arrange
		TaskCompletionSource closeGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource openGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink opened = new() { DisposeGate = closeGate.Task };
		ProbeTranscriptSink pending = new() { OpenGate = openGate.Task };
		using CancellationTokenSource cancel = new();
		Task<ISessionTranscript> opening = Composite(opened, pending).OpenAsync(Session, cancel.Token).AsTask();
		await cancel.CancelAsync();
		await WaitForAsync(() => opened.Transcripts.Count == 1 && opened.First.Disposals == 1);

		// Act
		openGate.SetResult();
		await WaitForAsync(() => pending.Transcripts.Count == 1 && pending.First.Disposals == 1);
		bool endedWithTheFirstClose = opening.IsCompleted;
		closeGate.SetResult();

		// Assert
		Assert.False(endedWithTheFirstClose);
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await opening.WaitAsync(TimeSpan.FromSeconds(10), Ct));
		Assert.Empty(_logger.Events);
	}

	/// <summary>
	/// Verifies that the failure that comes later from an opened member whose disposal was given up on after a cancellation is read and dropped: the runtime never reports it as an unobserved task exception. The test does
	/// not read the task itself, since reading it would hide a missing observer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheCallerCancelsAndTheAbandonedDisposalFailsLater_TheFailureIsReadAndDropped()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(LATE_CANCEL_DISPOSE_FAULT);

		// Act
		await GiveUpOnTheDisposalOfAnOpenedMemberThatFailsLaterAsync();
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
		OnlyLogged(TranscriptFailureCause.Close, "TimeoutException");
	}

	// The caller cancels, the disposal of the opened member is given up on at the cut, and then it fails. Nothing here may keep its task alive afterwards, so that the runtime can finalize it if nobody read its failure.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task GiveUpOnTheDisposalOfAnOpenedMemberThatFailsLaterAsync()
	{
		TaskCompletionSource closeGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource openGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink opened = new() { DisposeGate = closeGate.Task, DisposeThrows = new IOException(LATE_CANCEL_DISPOSE_FAULT) };
		ProbeTranscriptSink pending = new() { OpenGate = openGate.Task };
		using CancellationTokenSource cancel = new();
		Task<ISessionTranscript> opening = Composite(opened, pending).OpenAsync(Session, cancel.Token).AsTask();
		await cancel.CancelAsync();
		await WaitForAsync(() => opened.Transcripts.Count == 1 && opened.First.Disposals == 1);
		await _time.AdvanceUntilCompletedAsync(opening, _cut, maxSteps: 2000);
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await opening.WaitAsync(TimeSpan.FromSeconds(10), Ct));
		closeGate.SetResult();
		openGate.SetResult();
	}

	/// <summary>
	/// Verifies that the members are disposed concurrently: the second member is disposed before the first has finished, so a slow close does not delay the others.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_DisposesEveryMemberBeforeWaitingForAny()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink slow = new();
		ProbeTranscriptSink good = new();
		ISessionTranscript transcript = await OpenAsync(slow, good);
		slow.DisposeGate = gate.Task;

		// Act
		Task disposal = transcript.DisposeAsync().AsTask();

		// Assert
		Assert.False(disposal.IsCompleted);
		Assert.Equal(1, good.First.Disposals);
		gate.SetResult();
		await disposal.WaitAsync(TimeSpan.FromSeconds(10), Ct);
	}

	#endregion
}
