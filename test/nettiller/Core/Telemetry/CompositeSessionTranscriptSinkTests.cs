// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="CompositeSessionTranscriptSink"/>: every member is opened, appended to and disposed concurrently and in registration order; a member that throws, reports a fault or misses the cut is dropped without
/// touching the others; the wait is bounded by the cut, which is inside the bound of the session; and the composite faults only when no member is left.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CompositeSessionTranscriptSinkTests
{
	private const string LATE_OPEN_FAULT = "composite-test: the member that opened too late failed";

	private const string LATE_APPEND_FAULT = "composite-test: the member that appended too late failed";

	private const string LATE_DISPOSE_FAULT = "composite-test: the member that disposed too late failed";

	private const string LATE_CANCEL_DISPOSE_FAULT = "composite-test: the opened member that disposed too late after a cancellation failed";

	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(10);

	private static readonly TimeSpan _cut = TimeSpan.FromSeconds(9);

	private readonly ManualTimeProvider _time = new();

	private readonly EventLogger _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TranscriptSessionInfo Session { get; } = new() { SessionId = Guid.Parse("0194f2a8-c3d5-7b2e-9a41-c6d0b5e7f813"), DeviceType = "linux" };

	private static TranscriptEntry Entry(string text, TranscriptDirection direction = TranscriptDirection.Read) => new(TimeSpan.FromMilliseconds(5), direction, text);

	private CompositeSessionTranscriptSink Composite(params IReadOnlyList<ISessionTranscriptSink> members) => new(members, _time, _limit, _logger);

	private async Task<ISessionTranscript> OpenAsync(params IReadOnlyList<ISessionTranscriptSink> members) => await Composite(members).OpenAsync(Session, Ct);

	private async Task WaitForTimersAsync(int count)
	{
		for (int i = 0; i < 2000 && _time.LiveTimerCount < count; i++)
		{
			await Task.Delay(1, Ct);
		}

		Assert.True(_time.LiveTimerCount >= count, $"only {_time.LiveTimerCount} timers were created.");
	}

	private LoggedEvent OnlyLogged(TranscriptFailureCause cause, string exceptionType)
	{
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal("TranscriptUnavailable", logged.EventName);
		Assert.Equal(cause, logged.State["Cause"]);
		Assert.Equal(exceptionType, logged.State["ExceptionType"]);
		Assert.Equal(Session.SessionId, logged.State["SessionId"]);
		return logged;
	}

	#region Construction and the cut

	/// <summary>
	/// Verifies that the arguments are checked: no members, a null member, a null clock.
	/// </summary>
	[Fact]
	public void Constructor_RefusesNoMembers_ANullMember_AndANullClock()
	{
		// Arrange
		ProbeTranscriptSink member = new();

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => new CompositeSessionTranscriptSink(null!, _time, _limit));
		Assert.Throws<ArgumentException>(() => new CompositeSessionTranscriptSink([], _time, _limit));
		Assert.Throws<ArgumentNullException>(() => new CompositeSessionTranscriptSink([member, null!], _time, _limit));
		Assert.Throws<ArgumentNullException>(() => new CompositeSessionTranscriptSink([member], null!, _limit));
	}

	/// <summary>
	/// Verifies that the members are kept in the order they were given.
	/// </summary>
	[Fact]
	public void Members_KeepTheOrderOfRegistration()
	{
		// Arrange
		ProbeTranscriptSink first = new();
		ProbeTranscriptSink second = new();

		// Act
		CompositeSessionTranscriptSink composite = Composite(first, second);

		// Assert
		Assert.Equal([first, second], composite.Members);
	}

	/// <summary>
	/// Verifies that the cut is nine tenths of the bound of the session, and that a bound the session itself would not use (not positive) gives the cut of the default bound.
	/// </summary>
	/// <param name="seconds">The configured close timeout in seconds.</param>
	/// <param name="expectedSeconds">The cut in seconds.</param>
	[Theory]
	[InlineData(10, 9)]
	[InlineData(3, 2.7)]
	[InlineData(0, 9)]
	[InlineData(-5, 9)]
	public void Cut_IsNineTenthsOfTheBoundOfTheSession(double seconds, double expectedSeconds)
	{
		// Act
		CompositeSessionTranscriptSink composite = new([new ProbeTranscriptSink()], _time, TimeSpan.FromSeconds(seconds));

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), CompositeSessionTranscriptSink.CutOf(TimeSpan.FromSeconds(seconds)));
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), composite.Cut);
	}

	/// <summary>
	/// Verifies that a bound too large for a timer gives the cut of the default bound, as the session does.
	/// </summary>
	[Fact]
	public void Cut_OfABoundTooLargeForATimer_IsTheCutOfTheDefaultBound() =>
		Assert.Equal(TimeSpan.FromSeconds(9), CompositeSessionTranscriptSink.CutOf(TimeSpan.MaxValue));

	#endregion

	#region Opening

	/// <summary>
	/// Verifies that every member opens a transcript for the session, and that the answer is immediate when every member answers at once: no timer is created.
	/// </summary>
	[Fact]
	public async Task OpenAsync_OpensEveryMemberForTheSession_WithoutATimerWhenTheyAnswerAtOnce()
	{
		// Arrange
		ProbeTranscriptSink first = new();
		ProbeTranscriptSink second = new();

		// Act
		ValueTask<ISessionTranscript> opening = Composite(first, second).OpenAsync(Session, Ct);
		ISessionTranscript transcript = await opening;

		// Assert
		Assert.True(opening.IsCompletedSuccessfully);
		Assert.Equal(0, _time.LiveTimerCount);
		Assert.Same(Session, first.First.Session);
		Assert.Same(Session, second.First.Session);
		Assert.NotNull(transcript);
		Assert.Empty(_logger.Events);
	}

	/// <summary>
	/// Verifies that the members are opened concurrently: the second member is asked before the first one has answered, so the waits do not add up.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AsksEveryMemberBeforeWaitingForAny()
	{
		// Arrange
		TaskCompletionSource firstGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource secondGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink first = new() { OpenGate = firstGate.Task };
		ProbeTranscriptSink second = new() { OpenGate = secondGate.Task };

		// Act
		Task<ISessionTranscript> opening = Composite(first, second).OpenAsync(Session, Ct).AsTask();

		// Assert
		Assert.Equal(1, second.Opens);
		Assert.False(opening.IsCompleted);
		firstGate.SetResult();
		secondGate.SetResult();
		_ = await opening;
		Assert.Single(first.Transcripts);
		Assert.Single(second.Transcripts);
	}

	/// <summary>
	/// Verifies that a member whose open throws, synchronously or through its task, is left out and logged once with the step and the type of the exception, and that the others serve the session.
	/// </summary>
	/// <param name="synchronously">Whether the member throws from the call or faults its task.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task OpenAsync_WhenAMemberFails_LeavesItOut_AndServesTheSessionWithTheOthers(bool synchronously)
	{
		// Arrange
		ProbeTranscriptSink broken = new();
		if (synchronously)
		{
			broken.OpenThrows = new IOException("disk /secret/path is full");
		}
		else
		{
			broken.OpenFaults = new IOException("disk /secret/path is full");
		}

		ProbeTranscriptSink good = new();

		// Act
		ISessionTranscript transcript = await OpenAsync(broken, good);
		await transcript.AppendAsync(Entry("one"), Ct);
		await transcript.DisposeAsync();

		// Assert
		Assert.Equal("one", good.First.TextOf(TranscriptDirection.Read));
		Assert.Empty(broken.Transcripts);
		OnlyLogged(TranscriptFailureCause.Open, "IOException");
		Assert.DoesNotContain("secret", _logger.AllText, StringComparison.Ordinal);
		Assert.Equal(1, good.First.Disposals);
	}

	/// <summary>
	/// Verifies that a member that has not answered the open at the cut is left out, that the others serve the session at once, that the failure is logged with the type of a timeout, and that the transcript the late member
	/// opens after all is disposed instead of leaking.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenAMemberIsSlow_LeavesItOutAtTheCut_AndDisposesWhatItOpensLate()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink slow = new() { OpenGate = gate.Task };
		ProbeTranscriptSink good = new();
		Task<ISessionTranscript> opening = Composite(slow, good).OpenAsync(Session, Ct).AsTask();
		await WaitForTimersAsync(1);

		// Act
		_time.Advance(_cut);
		ISessionTranscript transcript = await opening.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();
		await WaitForAsync(() => slow.Transcripts.Count == 1 && slow.First.Disposals == 1);
		await transcript.AppendAsync(Entry("after"), Ct);

		// Assert
		OnlyLogged(TranscriptFailureCause.Open, "TimeoutException");
		Assert.Equal("after", good.First.TextOf(TranscriptDirection.Read));
		Assert.Equal(0, slow.First.AppendCalls);
	}

	/// <summary>
	/// Verifies that a slow open that later fails is read and dropped: the runtime never reports it as an unobserved task exception, and the answer of the composite does not change. The test does not read the task itself,
	/// since reading it would hide a missing observer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheSlowMemberFailsLater_TheFailureIsReadAndDropped()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(LATE_OPEN_FAULT);

		// Act
		await GiveUpOnAMemberThatOpensAndFailsLaterAsync();
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
		OnlyLogged(TranscriptFailureCause.Open, "TimeoutException");
	}

	// The member is given up on at the cut and then fails. Nothing here may keep the task of the open alive afterwards, so that the runtime can finalize it if nobody read its failure.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task GiveUpOnAMemberThatOpensAndFailsLaterAsync()
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink slow = new() { OpenGate = gate.Task, OpenFaults = new IOException(LATE_OPEN_FAULT) };
		ProbeTranscriptSink good = new();
		Task<ISessionTranscript> opening = Composite(slow, good).OpenAsync(Session, Ct).AsTask();
		await WaitForTimersAsync(1);
		_time.Advance(_cut);
		_ = await opening.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		gate.SetResult();
	}

	/// <summary>
	/// Verifies that when no member can open, the open fails with the exception of the first member in registration order, and that every failure is logged.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenNoMemberOpens_FailsWithTheFirstFailure_AndLogsEveryOne()
	{
		// Arrange
		ProbeTranscriptSink first = new() { OpenThrows = new InvalidOperationException("first") };
		ProbeTranscriptSink second = new() { OpenFaults = new IOException("second") };

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(async () => await OpenAsync(first, second));

		// Assert
		Assert.Equal("first", failure.Message);
		Assert.Equal(["InvalidOperationException", "IOException"], _logger.Events.Select(static logged => (string)logged.State["ExceptionType"]!));
		Assert.All(_logger.Events, static logged => Assert.Equal(TranscriptFailureCause.Open, logged.State["Cause"]));
	}

	/// <summary>
	/// Verifies that when no member answers at the cut, the open fails with a timeout.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenNoMemberAnswersAtTheCut_FailsWithATimeout()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink first = new() { OpenGate = gate.Task };
		ProbeTranscriptSink second = new() { OpenGate = gate.Task };
		Task<ISessionTranscript> opening = Composite(first, second).OpenAsync(Session, Ct).AsTask();
		await WaitForTimersAsync(1);

		// Act
		_time.Advance(_cut);

		// Assert
		_ = await Assert.ThrowsAsync<TimeoutException>(async () => await opening);
		Assert.Equal(2, _logger.Events.Count);
		gate.SetResult();
	}

	/// <summary>
	/// Verifies that a caller that cancels the open ends it with the cancellation, and that the transcripts of the members that did open are disposed.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheCallerCancels_ThrowsTheCancellation_AndDisposesWhatOpened()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProbeTranscriptSink opened = new();
		ProbeTranscriptSink pending = new() { OpenGate = gate.Task };
		using CancellationTokenSource cancel = new();
		Task<ISessionTranscript> opening = Composite(opened, pending).OpenAsync(Session, cancel.Token).AsTask();

		// Act
		await cancel.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await opening);
		Assert.Equal(1, opened.First.Disposals);
		Assert.Empty(_logger.Events);
		gate.SetResult();
		await WaitForAsync(() => pending.Transcripts.Count == 1 && pending.First.Disposals == 1);
	}

	/// <summary>
	/// Verifies that a member that opens with an exception of the cancellation of the caller is not a failure of the member: the cancellation reaches the caller.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenAMemberThrowsTheCancellationOfTheCaller_ThrowsIt()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		ProbeTranscriptSink member = new();
		await cancel.CancelAsync();
		member.OpenThrows = new OperationCanceledException(cancel.Token);

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Composite(member, new ProbeTranscriptSink()).OpenAsync(Session, cancel.Token));
		Assert.Empty(_logger.Events);
	}

	#endregion

	// A sink whose transcript throws from the call of DisposeAsync itself, not through the task it returns.
	private sealed class SyncThrowingDisposeSink : ISessionTranscriptSink
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the transcript and disposes it.")]
		public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISessionTranscript>(new Transcript());

		private sealed class Transcript : ISessionTranscript
		{
			public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

			public ValueTask DisposeAsync() => throw new InvalidOperationException("the close failed");
		}
	}

	private static async Task WaitForAsync(Func<bool> condition)
	{
		for (int i = 0; i < 2000 && !condition(); i++)
		{
			await Task.Delay(1, Ct);
		}

		Assert.True(condition(), "the condition did not hold in time.");
	}
}
