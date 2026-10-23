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
public sealed class CompositeSessionTranscriptSinkTests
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
