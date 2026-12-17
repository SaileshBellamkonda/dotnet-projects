// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class ApprovalOperationFilterTests
{
	#region Fail closed

	/// <summary>
	/// Verifies that a hook that throws at once denies with the fixed message and the code <c>approval.failed</c>, that what it threw is neither in the message nor chained, and that the pipeline never runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookThrows_DeniesWithTheFailedCode_AndDoesNotRepeatWhatItThrew()
	{
		// Arrange
		RecordingApprovalHook hook = new() { ThrowsSynchronously = new InvalidOperationException("ticket CR-4711 for core-sw-1.example.com is closed") };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.DoesNotContain("CR-4711", refusal.ToString(), StringComparison.Ordinal);
		Assert.Equal(0, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a hook whose task faults denies in the same way.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheTaskOfTheHookFaults_DeniesWithTheFailedCode()
	{
		// Arrange
		RecordingApprovalHook hook = new() { Faults = new IOException("backend at 10.9.8.7 unreachable") };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.DoesNotContain("10.9.8.7", refusal.ToString(), StringComparison.Ordinal);
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook that answers with no decision at all denies with the code <c>approval.failed</c>: silence is not consent.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookAnswersNull_DeniesWithTheFailedCode()
	{
		// Arrange
		RecordingApprovalHook hook = new() { Decision = null };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook that cancels itself while neither the caller nor the timeout asked for it (it throws its own <see cref="OperationCanceledException"/>) denies, and is not taken for a cancellation by the caller.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookCancelsItself_DeniesWithTheFailedCode()
	{
		// Arrange
		RecordingApprovalHook hook = new() { Faults = new OperationCanceledException("the hook gave up") };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook that throws an <see cref="OperationCanceledException"/> from the call itself, with no cancellation requested, denies in the same way.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookThrowsCancellationAtOnce_DeniesWithTheFailedCode()
	{
		// Arrange
		RecordingApprovalHook hook = new() { ThrowsSynchronously = new OperationCanceledException() };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await InvokeAsync(Filter(hook)));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
	}

	/// <summary>
	/// Verifies that a fatal <see cref="OutOfMemoryException"/> from a hook, thrown at once or in its task, is not taken for a failure of the hook: it is not caught, so it is not turned into a denial.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test proves that the fatal exception is not caught.")]
	public async Task InvokeAsync_WhenTheHookRunsOutOfMemory_DoesNotCatchIt()
	{
		// Arrange
		RecordingApprovalHook atOnce = new() { ThrowsSynchronously = new OutOfMemoryException() };
		RecordingApprovalHook inTheTask = new() { Faults = new OutOfMemoryException() };

		// Act and Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await InvokeAsync(Filter(atOnce)));
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await InvokeAsync(Filter(inTheTask)));
		Assert.Equal(0, _continued);
	}

	/// <summary>
	/// Verifies that a hook that does not answer within the timeout denies with the code <c>approval.timeout</c>, to the millisecond: not before the timeout has passed on the clock, and at once when it has. The hook ignores its
	/// token, so only the filter can end the wait, and no timer is left.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookDoesNotAnswerInTime_DeniesWithTheTimeoutCode_OnTheFakeClock()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Ignoring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();

		// Act
		Assert.Equal(1, _time.LiveTimerCount);
		_time.Advance(_timeout - TimeSpan.FromMilliseconds(1));

		// The timeout is a timer of the fake clock, which cancels the token of the hook inside Advance: a token that is not canceled means the wait cannot have ended.
		bool earlyExpiry = hook.Tokens[0].IsCancellationRequested;
		bool earlyEnd = call.IsCompleted;
		_time.Advance(TimeSpan.FromMilliseconds(1));
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.False(earlyExpiry);
		Assert.False(earlyEnd);
		Assert.Equal(RefusalText("approval.timeout"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.Equal(0, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
		Assert.True(hook.Tokens[0].IsCancellationRequested);
	}

	/// <summary>
	/// Verifies that a hook that honours the token it is given, and so ends with a cancellation when the timeout passes, is still told apart from a cancellation by the caller: it denies with the code <c>approval.timeout</c>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookHonoursItsTokenAtTheTimeout_DeniesWithTheTimeoutCode()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Honouring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();

		// Act
		_time.Advance(_timeout);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.Equal(RefusalText("approval.timeout"), refusal.Message);
		Assert.Equal(0, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the failure that comes later from a hook which was given up on (it ignored its token) is read and dropped: the runtime never reports it as an unobserved task exception, and it changes nothing for the
	/// caller. The test does not read the task itself, since reading it would hide a missing observer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheAbandonedHookFailsLater_ItsFailureIsReadAndDropped()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(LATE_HOOK_FAULT);

		// Act
		await GiveUpOnAHookThatFailsLaterAsync();
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
		Assert.Equal(0, _continued);
	}

	// The hook ignores its token, is given up on at the timeout, and then faults. Nothing here may keep the task of the hook alive afterwards, so that the runtime can finalize it if nobody read its failure.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task GiveUpOnAHookThatFailsLaterAsync()
	{
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Ignoring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();
		_time.Advance(_timeout);
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));
		pending.SetException(new IOException(LATE_HOOK_FAULT));
	}

	/// <summary>
	/// Verifies that a hook that answers after a wait shorter than the timeout is believed: the answer is an allowance, the operation runs, and the timer of the timeout is gone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookAnswersBeforeTheTimeout_UsesTheAnswer()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Ignoring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();

		// Act
		_time.Advance(TimeSpan.FromSeconds(29));
		pending.SetResult(ApprovalDecision.Allow());
		string result = await call.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Assert
		Assert.Equal("result", result);
		Assert.Equal(1, _continued);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a hook that answers with a denial after a wait is believed too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookDeniesAfterAWait_UsesTheAnswer()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision> pending = NewPending();
		RecordingApprovalHook hook = new() { Handler = Ignoring(pending) };
		Task<string> call = InvokeAsync(Filter(hook)).AsTask();

		// Act
		_time.Advance(TimeSpan.FromSeconds(5));
		pending.SetResult(ApprovalDecision.Deny("four-eyes.missing"));
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.Equal(RefusalText("four-eyes.missing"), refusal.Message);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	#endregion
}
