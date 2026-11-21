// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The tests of the fault-injecting transport itself: what it passes through, what it forwards, and what each fault does to the text that a wrapped transport answers, on a wrapped transport that answers every write at once and on the manual clock.
/// </summary>
public sealed partial class FaultInjectingTransportTests
{
	private const string ANSWER = "answer\r\n";

	private static (FaultInjectingTransport Transport, TransportDouble Inner) Wrap(FaultPlan faults, ManualTimeProvider clock, string? greeting = null)
	{
		TransportDouble inner = new();
		if (greeting is not null)
		{
			inner.Enqueue(greeting);
		}

		inner.AfterWrite = () => inner.Enqueue(ANSWER);
		return (new FaultInjectingTransport(inner, faults, clock), inner);
	}

	/// <summary>
	/// Verifies that a transport with no fault passes a write through as it came, with the token of the call, and passes what the wrapped transport has queued to the reader.
	/// </summary>
	[Fact]
	public async Task Transport_WithNoFault_PassesWritesAndReadsThrough()
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty, _clock, greeting: "Welcome\r\nlab1>");
		using CancellationTokenSource source = new();

		// Act
		string greeting = transport.ReadAvailable();
		await transport.WriteAsync("show version\r", source.Token);
		string answer = transport.ReadAvailable();

		// Assert
		Assert.Equal("Welcome\r\nlab1>", greeting);
		Assert.Equal(["show version\r"], inner.Writes);
		Assert.Equal(source.Token, inner.WriteToken);
		Assert.Equal(ANSWER, answer);
		Assert.Equal(string.Empty, transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a wait on a transport with no fault and nothing queued is the wait of the wrapped transport: it gets the timeout and the token of the call, its answer is the answer of the call, and the manual clock is not touched.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithNoFaultAndNothingQueued_IsTheWaitOfTheWrappedTransport()
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty, _clock);
		using CancellationTokenSource source = new();

		// Act
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(7), source.Token);

		// Assert
		Assert.False(arrived);
		Assert.Equal((1, TimeSpan.FromSeconds(7), source.Token), (inner.WaitCalls, inner.WaitTimeout, inner.WaitToken));
		Assert.Equal(TimeSpan.Zero, _clock.Elapsed);
	}

	/// <summary>
	/// Verifies that a wait on a transport with no fault, when the wrapped transport has text, answers true at once without waiting and without touching the manual clock, and that the text is then readable.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithNoFaultAndTextQueued_AnswersAtOnce()
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty, _clock, greeting: "lab1>");

		// Act
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(7), Ct);

		// Assert
		Assert.True(arrived);
		Assert.Equal(0, inner.WaitCalls);
		Assert.Equal(TimeSpan.Zero, _clock.Elapsed);
		Assert.Equal("lab1>", transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies a wait during which the wrapped transport delivers text: the transport answers true and the text is readable at once, as it would be from the wrapped transport itself.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WhenTheWrappedTransportDeliversWhileItWaits_ReleasesTheTextAtOnce()
	{
		// Arrange
		FaultInjectingTransport transport = new(new ArrivingTransport(), FaultPlan.Empty, _clock);

		// Act
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		string text = transport.ReadAvailable();

		// Assert
		Assert.True(arrived);
		Assert.Equal("arrived", text);
		Assert.Equal(TimeSpan.Zero, _clock.Elapsed);
	}

	/// <summary>
	/// Verifies that the abort of the transport reaches the wrapped transport when that one can be aborted, once for each call, and does nothing when it cannot, as the session treats a transport that cannot be aborted.
	/// </summary>
	[Fact]
	public void Abort_ReachesTheWrappedTransportWhenItCanBeAborted()
	{
		// Arrange
		ProbeTransport probe = new();
		FaultInjectingTransport abortable = new(probe, FaultPlan.Empty, _clock);
		FaultInjectingTransport fixedOne = new(new TransportDouble(), FaultPlan.Empty, _clock);

		// Act
		abortable.Abort();
		abortable.Abort();
		Exception? failure = Record.Exception(fixedOne.Abort);

		// Assert
		Assert.Equal(2, probe.Aborts);
		Assert.Null(failure);
		Assert.True(fixedOne.IsAlive);
	}

	/// <summary>
	/// Verifies that the connection details are the ones that the wrapped transport learned, the very same value, and details with no member set when it has none.
	/// </summary>
	[Fact]
	public void ConnectionDetails_AreTheOnesOfTheWrappedTransport_OrEmptyWhenItHasNone()
	{
		// Arrange
		DeviceConnectionDetails learned = new() { ServerVersion = "SSH-2.0-test" };
		ProbeTransport probe = new() { ConnectionDetails = learned };
		FaultInjectingTransport faulted = new(probe, FaultPlan.Empty, _clock);
		FaultInjectingTransport bare = new(new TransportDouble(), FaultPlan.Empty, _clock);

		// Act
		DeviceConnectionDetails forwarded = faulted.ConnectionDetails;
		DeviceConnectionDetails empty = bare.ConnectionDetails;

		// Assert
		Assert.Same(learned, forwarded);
		Assert.Equal(new DeviceConnectionDetails(), empty);
	}

	/// <summary>
	/// Verifies that the transport is alive as long as the wrapped transport is, and that disposing it disposes the wrapped transport once, whatever the number of calls.
	/// </summary>
	[Fact]
	public async Task IsAlive_FollowsTheWrappedTransport_AndDisposeDisposesItOnce()
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty, _clock);

		// Act
		bool before = transport.IsAlive;
		inner.Alive = false;
		bool after = transport.IsAlive;
		await transport.DisposeAsync();
		await transport.DisposeAsync();

		// Assert
		Assert.True(before);
		Assert.False(after);
		Assert.Equal(1, inner.Disposals);
	}

	/// <summary>
	/// Verifies that the constructor and the write refuse a <see langword="null"/> argument and name it.
	/// </summary>
	[Fact]
	public async Task Transport_WithNullArguments_Throws()
	{
		// Arrange
		TransportDouble inner = new();
		FaultInjectingTransport transport = new(inner, FaultPlan.Empty, _clock);

		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentNullException>(() => new FaultInjectingTransport(null!, FaultPlan.Empty, _clock)).ParamName,
			Assert.Throws<ArgumentNullException>(() => new FaultInjectingTransport(inner, null!, _clock)).ParamName,
			Assert.Throws<ArgumentNullException>(() => new FaultInjectingTransport(inner, FaultPlan.Empty, null!)).ParamName,
			(await Assert.ThrowsAsync<ArgumentNullException>(async () => await transport.WriteAsync(null!, Ct))).ParamName,
		];

		// Assert
		Assert.Equal(["inner", "faults", "time", "data"], names);
	}

	/// <summary>
	/// Verifies that a write whose line has a fault is matched on the line alone, as the session wrote it without its line ending, character for character: every line ending matches, a longer line, a shorter line and another case do not.
	/// </summary>
	/// <param name="written">What the session wrote.</param>
	/// <param name="matches">Whether the fault of the line <c>commit</c> applies to it.</param>
	[Theory]
	[InlineData("commit", true)]
	[InlineData("commit\r", true)]
	[InlineData("commit\n", true)]
	[InlineData("commit\r\n", true)]
	[InlineData("commit\r\r\n", true)]
	[InlineData("commit \r", false)]
	[InlineData("commit\t\r", false)]
	[InlineData("commit confirmed 5\r", false)]
	[InlineData("commi\r", false)]
	[InlineData("Commit\r", false)]
	[InlineData(" commit\r", false)]
	public async Task Write_OfALine_IsMatchedOnTheLineWithoutItsEnding(string written, bool matches)
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty.DropAfter("commit"), _clock);

		// Act
		await transport.WriteAsync(written, Ct);

		// Assert
		Assert.Equal(!matches, transport.IsAlive);
		Assert.Equal(matches ? string.Empty : ANSWER, transport.ReadAvailable());
		Assert.Equal([written], inner.Writes);
	}

	/// <summary>
	/// Verifies that a fault applies to the line it was added for and to no other: a description that has two faults for two lines faults each of them, and a description that another one was derived from does not change.
	/// </summary>
	[Fact]
	public async Task Faults_BelongToTheirOwnLine_AndADerivedDescriptionLeavesItsParentAsItWas()
	{
		// Arrange
		FaultPlan parent = FaultPlan.Empty.DropAfter("commit");
		FaultPlan child = parent.Delay("show version", TimeSpan.FromSeconds(3));
		(FaultInjectingTransport parentTransport, _) = Wrap(parent, _clock);
		(FaultInjectingTransport childTransport, _) = Wrap(child, _clock);

		// Act
		await parentTransport.WriteAsync("show version\r", Ct);
		string parentAnswer = parentTransport.ReadAvailable();
		await childTransport.WriteAsync("show version\r", Ct);
		string childAnswer = childTransport.ReadAvailable();
		await childTransport.WriteAsync("commit\r", Ct);

		// Assert
		Assert.Equal(ANSWER, parentAnswer);
		Assert.Equal(string.Empty, childAnswer);
		Assert.False(childTransport.IsAlive);
	}

	/// <summary>
	/// Verifies that the first fault that was added for a line is the one that applies: a drop that was added before a delay for the same line drops, and the delay is never reached.
	/// </summary>
	[Fact]
	public async Task Faults_ForTheSameLine_ApplyInTheOrderTheyWereAdded()
	{
		// Arrange
		(FaultInjectingTransport transport, _) = Wrap(FaultPlan.Empty.DropAfter("commit").Delay("commit", TimeSpan.FromSeconds(3)).DropBefore("commit"), _clock);

		// Act
		await transport.WriteAsync("commit\r", Ct);

		// Assert
		Assert.False(transport.IsAlive);
		Assert.Equal(TimeSpan.Zero, _clock.Elapsed);
	}

	/// <summary>
	/// Verifies a drop before the write: the write fails with a connection failure with a fixed message, the wrapped transport never gets the line, the transport reports itself closed, every later write fails the same way, and nothing the wrapped transport says afterwards
	/// is read or waited for.
	/// </summary>
	[Fact]
	public async Task DropBefore_FailsTheWrite_AndTheTransportStaysClosed()
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty.DropBefore("commit"), _clock);

		// Act
		DeviceConnectionException first = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync("commit\r", Ct));
		DeviceConnectionException second = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync("show version\r", Ct));
		inner.Enqueue("late");
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.Equal("The connection was dropped by an injected fault.", first.Message);
		Assert.Equal(first.Message, second.Message);
		Assert.Empty(inner.Writes);
		Assert.False(transport.IsAlive);
		Assert.False(arrived);
		Assert.Equal(0, inner.WaitCalls);
		Assert.Equal(string.Empty, transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies a drop after the write: the wrapped transport gets the line, the answer is withheld, the transport reports itself closed from then on, text that the wrapped transport makes readable afterwards is never read, and a later write fails with the connection failure.
	/// </summary>
	[Fact]
	public async Task DropAfter_SendsTheLine_WithholdsTheAnswer_AndTheTransportStaysClosed()
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty.DropAfter("commit"), _clock);

		// Act
		await transport.WriteAsync("commit\r", Ct);
		inner.Enqueue("late");
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		string read = transport.ReadAvailable();
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync("show version\r", Ct));

		// Assert
		Assert.Equal(["commit\r"], inner.Writes);
		Assert.False(transport.IsAlive);
		Assert.False(arrived);
		Assert.Equal(0, inner.WaitCalls);
		Assert.Equal(string.Empty, read);
		Assert.Equal("The connection was dropped by an injected fault.", failure.Message);
	}

	/// <summary>
	/// Verifies a delayed answer on the manual clock: nothing is readable before the delay, a wait shorter than what is left advances the clock by its whole timeout and answers false, the wait that reaches the release moment advances the clock by what was left and answers
	/// true, and the text is then readable, whole.
	/// </summary>
	[Fact]
	public async Task Delay_HoldsTheAnswerUntilTheDelayHasPassedOnTheManualClock()
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)), _clock);
		await transport.WriteAsync("show version\r", Ct);

		// Act
		string before = transport.ReadAvailable();
		bool firstWait = await transport.WaitForDataAsync(TimeSpan.FromSeconds(2), Ct);
		TimeSpan afterFirst = _clock.Elapsed;
		string stillHeld = transport.ReadAvailable();
		bool secondWait = await transport.WaitForDataAsync(TimeSpan.FromSeconds(2), Ct);
		TimeSpan afterSecond = _clock.Elapsed;
		string answer = transport.ReadAvailable();

		// Assert
		Assert.Equal(string.Empty, before);
		Assert.False(firstWait);
		Assert.Equal(TimeSpan.FromSeconds(2), afterFirst);
		Assert.Equal(string.Empty, stillHeld);
		Assert.True(secondWait);
		Assert.Equal(TimeSpan.FromSeconds(3), afterSecond);
		Assert.Equal(ANSWER, answer);
		Assert.Equal(0, inner.WaitCalls);
	}

	/// <summary>
	/// Verifies a delayed answer that is waited for with no timeout, or with exactly the time that is left: the wait ends at the release moment, true, with the clock at that moment and not beyond.
	/// </summary>
	/// <param name="seconds">The timeout in seconds, or a negative number for a wait with no timeout.</param>
	[Theory]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(-1)]
	public async Task Delay_WaitedForUntilItArrives_EndsAtTheReleaseMoment(int seconds)
	{
		// Arrange
		(FaultInjectingTransport transport, _) = Wrap(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)), _clock);
		await transport.WriteAsync("show version\r", Ct);
		TimeSpan timeout = seconds < 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(seconds);

		// Act
		bool arrived = await transport.WaitForDataAsync(timeout, Ct);

		// Assert
		Assert.True(arrived);
		Assert.Equal(TimeSpan.FromSeconds(3), _clock.Elapsed);
		Assert.Equal(ANSWER, transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a delayed answer is released by the clock alone, without a wait: the text is not readable one tick before the moment and is readable at it, so a test that advances the clock itself sees the answer arrive.
	/// </summary>
	[Fact]
	public async Task Delay_IsReleasedByTheClockAtTheMomentItIsDue()
	{
		// Arrange
		(FaultInjectingTransport transport, _) = Wrap(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)), _clock);
		await transport.WriteAsync("show version\r", Ct);

		// Act
		_clock.Advance(TimeSpan.FromSeconds(3) - TimeSpan.FromTicks(1));
		string early = transport.ReadAvailable();
		_clock.Advance(TimeSpan.FromTicks(1));
		string due = transport.ReadAvailable();

		// Assert
		Assert.Equal(string.Empty, early);
		Assert.Equal(ANSWER, due);
	}

	/// <summary>
	/// Verifies that text keeps its order: the answer to a line that has no fault does not overtake the answer to an earlier line that was delayed, and both are released together when the first one is due.
	/// </summary>
	[Fact]
	public async Task Delay_KeepsTheOrderOfTheAnswers()
	{
		// Arrange
		(FaultInjectingTransport transport, _) = Wrap(FaultPlan.Empty.Delay("slow", TimeSpan.FromSeconds(3)), _clock);
		await transport.WriteAsync("slow\r", Ct);
		await transport.WriteAsync("fast\r", Ct);

		// Act
		string early = transport.ReadAvailable();
		_clock.Advance(TimeSpan.FromSeconds(3));
		string due = transport.ReadAvailable();

		// Assert
		Assert.Equal(string.Empty, early);
		Assert.Equal(ANSWER + ANSWER, due);
	}

	/// <summary>
	/// Verifies that a wait that is cancelled is cancelled whatever the transport holds: with an answer held back by a delay, the wait throws instead of advancing the clock.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithACancelledToken_ThrowsEvenWhileAnAnswerIsHeld()
	{
		// Arrange
		(FaultInjectingTransport transport, _) = Wrap(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)), _clock);
		await transport.WriteAsync("show version\r", Ct);
		using CancellationTokenSource source = new();
		await source.CancelAsync();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), source.Token));

		// Assert
		Assert.Equal(TimeSpan.Zero, _clock.Elapsed);
	}

	/// <summary>
	/// Verifies a flood of garbage: the answer of the wrapped transport is replaced by whole lines of noise, as many as it takes to reach the number of characters (one line is fifteen characters), readable at once, and the wrapped transport still got the line.
	/// </summary>
	/// <param name="characters">The least number of characters that was asked for.</param>
	/// <param name="lines">How many lines of noise the flood is made of.</param>
	[Theory]
	[InlineData(1, 1)]
	[InlineData(15, 1)]
	[InlineData(16, 2)]
	[InlineData(31, 3)]
	public async Task FloodGarbage_ReplacesTheAnswerWithWholeLinesOfNoise(int characters, int lines)
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty.FloodGarbage("show version", characters), _clock);
		await transport.WriteAsync("show version\r", Ct);

		// Act
		bool arrived = await transport.WaitForDataAsync(TimeSpan.Zero, Ct);
		string flood = transport.ReadAvailable();

		// Assert
		Assert.True(arrived);
		Assert.Equal(string.Concat(Enumerable.Repeat("q7!Zr@k2&w9^m\r\n", lines)), flood);
		Assert.Equal(["show version\r"], inner.Writes);
		Assert.Equal(TimeSpan.Zero, _clock.Elapsed);
	}

	/// <summary>
	/// Verifies a flood of escape sequences: the answer of the wrapped transport is replaced by whole insert-line sequences, as many as it takes to reach the number of characters (one sequence is five characters), readable at once.
	/// </summary>
	/// <param name="characters">The least number of characters that was asked for.</param>
	/// <param name="sequences">How many sequences the flood is made of.</param>
	[Theory]
	[InlineData(1, 1)]
	[InlineData(5, 1)]
	[InlineData(6, 2)]
	[InlineData(11, 3)]
	public async Task FloodAnsi_ReplacesTheAnswerWithWholeEscapeSequences(int characters, int sequences)
	{
		// Arrange
		(FaultInjectingTransport transport, _) = Wrap(FaultPlan.Empty.FloodAnsi("show version", characters), _clock);
		await transport.WriteAsync("show version\r", Ct);

		// Act
		string flood = transport.ReadAvailable();

		// Assert
		Assert.Equal(string.Concat(Enumerable.Repeat("\u001b[64L", sequences)), flood);
	}

	/// <summary>
	/// Verifies a prompt that arrives in two pieces: the answer without its last characters is readable at once, a wait for the second piece advances the clock by exactly the gap, and the last characters are then readable.
	/// </summary>
	[Fact]
	public async Task SplitPrompt_ReleasesTheEndOfTheAnswerAfterTheGap()
	{
		// Arrange
		TransportDouble inner = new();
		FaultInjectingTransport transport = new(inner, FaultPlan.Empty.SplitPrompt("show version", 2, TimeSpan.FromMilliseconds(100)), _clock);
		inner.AfterWrite = () => inner.Enqueue("out\r\nlab1(cfg)#");
		await transport.WriteAsync("show version\r", Ct);

		// Act
		string head = transport.ReadAvailable();
		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		TimeSpan elapsed = _clock.Elapsed;
		string tail = transport.ReadAvailable();

		// Assert
		Assert.Equal("out\r\nlab1(cfg", head);
		Assert.True(arrived);
		Assert.Equal(TimeSpan.FromMilliseconds(100), elapsed);
		Assert.Equal(")#", tail);
	}

	/// <summary>
	/// Verifies that an answer that is not longer than the part that is held back waits for the gap as a whole, and that an answer that is empty releases nothing.
	/// </summary>
	/// <param name="answer">What the wrapped transport answers.</param>
	/// <param name="heldAtOnce">What is readable at once.</param>
	[Theory]
	[InlineData("a", "")]
	[InlineData("ab", "")]
	[InlineData("abc", "a")]
	[InlineData("", "")]
	public async Task SplitPrompt_WithAnAnswerThatIsShort_HoldsItWholeOrNothing(string answer, string heldAtOnce)
	{
		// Arrange
		TransportDouble inner = new();
		FaultInjectingTransport transport = new(inner, FaultPlan.Empty.SplitPrompt("show version", 2, TimeSpan.FromMilliseconds(100)), _clock);
		inner.AfterWrite = () => inner.Enqueue(answer);
		await transport.WriteAsync("show version\r", Ct);

		// Act
		string head = transport.ReadAvailable();
		_clock.Advance(TimeSpan.FromMilliseconds(100));
		string all = head + transport.ReadAvailable();

		// Assert
		Assert.Equal(heldAtOnce, head);
		Assert.Equal(answer, all);
	}

	/// <summary>
	/// Verifies a password that has expired: the first text of the wrapped transport is replaced by the question of a program that changes a password, and the device says nothing more: the text that follows is discarded, and the wrapped transport's own text is never shown.
	/// </summary>
	[Fact]
	public void ExpirePassword_ReplacesTheFirstText_AndTheDeviceSaysNothingMore()
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty.ExpirePassword(), _clock, greeting: "Welcome\r\nlab1>");

		// Act
		string first = transport.ReadAvailable();
		inner.Enqueue("later");
		string second = transport.ReadAvailable();

		// Assert
		Assert.Equal("WARNING: Your password has expired.\r\nYou must change your password now and log in again!\r\nChanging password for user.\r\nCurrent password: ", first);
		Assert.Equal(string.Empty, second);
	}

	/// <summary>
	/// Verifies that the output of an expired password can be given, that a second description of it replaces the first, and that a device that said nothing yet shows nothing: the replacement waits for the first text.
	/// </summary>
	[Fact]
	public void ExpirePassword_WithTheOutputGiven_ShowsThatOutputWhenTheDeviceSpeaksFirst()
	{
		// Arrange
		(FaultInjectingTransport transport, TransportDouble inner) = Wrap(FaultPlan.Empty.ExpirePassword("first: ").ExpirePassword("Old password: "), _clock);

		// Act
		string silent = transport.ReadAvailable();
		inner.Enqueue("Welcome\r\nlab1>");
		string spoken = transport.ReadAvailable();
		inner.Enqueue("more");
		string afterwards = transport.ReadAvailable();

		// Assert
		Assert.Equal(string.Empty, silent);
		Assert.Equal("Old password: ", spoken);
		Assert.Equal(string.Empty, afterwards);
	}

	/// <summary>
	/// Verifies that a description with an expired password keeps the faults that were added to it before and after, and that the faults keep the output: the order of the calls does not matter.
	/// </summary>
	[Fact]
	public async Task ExpirePassword_KeepsTheOtherFaults_AndTheOtherFaultsKeepIt()
	{
		// Arrange
		(FaultInjectingTransport before, _) = Wrap(FaultPlan.Empty.DropAfter("commit").ExpirePassword("Old password: "), _clock, greeting: "x");
		(FaultInjectingTransport after, _) = Wrap(FaultPlan.Empty.ExpirePassword("Old password: ").DropAfter("commit"), _clock, greeting: "x");

		// Act
		string beforeText = before.ReadAvailable();
		string afterText = after.ReadAvailable();
		await before.WriteAsync("commit\r", Ct);
		await after.WriteAsync("commit\r", Ct);

		// Assert
		Assert.Equal(("Old password: ", "Old password: "), (beforeText, afterText));
		Assert.False(before.IsAlive);
		Assert.False(after.IsAlive);
	}

	/// <summary>
	/// Verifies that what the device said before a faulted line was written is delivered as it came, ahead of the fault: a greeting that is waiting in the wrapped transport when the line is written is readable at once, whether the answer to the line is delayed or withheld by a
	/// drop, and is not held back or lost with the answer.
	/// </summary>
	/// <param name="drop">Whether the fault of the line drops the connection after the write; otherwise it delays the answer.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Write_OfAFaultedLine_DeliversWhatTheDeviceSaidBeforeAheadOfTheFault(bool drop)
	{
		// Arrange
		FaultPlan faults = drop ? FaultPlan.Empty.DropAfter("x") : FaultPlan.Empty.Delay("x", TimeSpan.FromSeconds(3));
		(FaultInjectingTransport transport, _) = Wrap(faults, _clock, greeting: "Welcome");

		// Act
		await transport.WriteAsync("x\r", Ct);
		string atOnce = transport.ReadAvailable();
		_clock.Advance(TimeSpan.FromSeconds(3));
		string later = transport.ReadAvailable();

		// Assert
		Assert.Equal("Welcome", atOnce);
		Assert.Equal(drop ? string.Empty : ANSWER, later);
	}

	/// <summary>
	/// Verifies that a wait after the password expired answers false when all that the wrapped transport makes readable during the wait is discarded: the wrapped transport signals text, the text is the device's, which says nothing more, so there is no data and the transport
	/// says so. The first wait, for the first text of the device, answers true and reads the question.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_AfterTheExpiredPassword_AnswersFalseWhenTheTextThatArrivesDuringTheWaitIsDiscarded()
	{
		// Arrange
		FaultInjectingTransport transport = new(new ArrivingTransport(), FaultPlan.Empty.ExpirePassword(), _clock);

		// Act
		bool first = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		string question = transport.ReadAvailable();
		bool second = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		string afterwards = transport.ReadAvailable();

		// Assert
		Assert.True(first);
		Assert.Equal(EXPIRED_QUESTION, question);
		Assert.False(second);
		Assert.Equal(string.Empty, afterwards);
	}

	/// <summary>
	/// Verifies a wait with no time at all while an answer is held for later: it answers false at once and the manual clock does not move, where a wait with time advances it to the moment of the answer.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithNoTimeWhileAnAnswerIsHeld_AnswersFalseAndLeavesTheClockAlone()
	{
		// Arrange
		(FaultInjectingTransport transport, _) = Wrap(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)), _clock);
		await transport.WriteAsync("show version\r", Ct);

		// Act
		bool arrived = await transport.WaitForDataAsync(TimeSpan.Zero, Ct);

		// Assert
		Assert.False(arrived);
		Assert.Equal(TimeSpan.Zero, _clock.Elapsed);
		Assert.Equal(string.Empty, transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a fault applies to every write of its line and not to the first only: a delay holds the answer to the second write of the line as it held the answer to the first, from the moment of that write.
	/// </summary>
	[Fact]
	public async Task Faults_ApplyToEveryWriteOfTheirLine()
	{
		// Arrange
		(FaultInjectingTransport transport, _) = Wrap(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)), _clock);

		// Act
		await transport.WriteAsync("show version\r", Ct);
		_clock.Advance(TimeSpan.FromSeconds(3));
		string first = transport.ReadAvailable();
		await transport.WriteAsync("show version\r", Ct);
		string heldAgain = transport.ReadAvailable();
		_clock.Advance(TimeSpan.FromSeconds(3));
		string second = transport.ReadAvailable();

		// Assert
		Assert.Equal((ANSWER, string.Empty, ANSWER), (first, heldAgain, second));
	}

	/// <summary>
	/// Verifies that text that was held back before a drop is still released after it, whether the drop came before a later write or after it: the wait that reaches the moment of the held text answers true, the clock is at that moment, and the text is readable whole.
	/// </summary>
	/// <param name="beforeTheWrite">Whether the drop is the one before the write of the later line; otherwise it is the one after it.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Drop_ReleasesTheTextThatWasHeldBackBeforeIt(bool beforeTheWrite)
	{
		// Arrange
		FaultPlan drop = beforeTheWrite ? FaultPlan.Empty.DropBefore("commit") : FaultPlan.Empty.DropAfter("commit");
		(FaultInjectingTransport transport, _) = Wrap(drop.Delay("show version", TimeSpan.FromSeconds(3)), _clock);
		await transport.WriteAsync("show version\r", Ct);

		// Act
		if (beforeTheWrite)
		{
			_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync("commit\r", Ct));
		}
		else
		{
			await transport.WriteAsync("commit\r", Ct);
		}

		bool arrived = await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct);
		TimeSpan at = _clock.Elapsed;
		string text = transport.ReadAvailable();

		// Assert
		Assert.False(transport.IsAlive);
		Assert.True(arrived);
		Assert.Equal(TimeSpan.FromSeconds(3), at);
		Assert.Equal(ANSWER, text);
	}

	/// <summary>
	/// Verifies that the longest delay that a description takes does not overflow the clock: with the manual clock far from zero a delay of 365 days is held until exactly that long after the write, and the answer is readable at that moment and not one tick before.
	/// </summary>
	[Fact]
	public async Task Delay_OfTheLongestTime_IsHeldUntilExactlyThatLongAfterTheWrite()
	{
		// Arrange
		TimeSpan longest = TimeSpan.FromDays(365);
		_clock.Advance(TimeSpan.FromDays(36500));
		(FaultInjectingTransport transport, _) = Wrap(FaultPlan.Empty.Delay("show version", longest), _clock);

		// Act
		await transport.WriteAsync("show version\r", Ct);
		_clock.Advance(longest - TimeSpan.FromTicks(1));
		string early = transport.ReadAvailable();
		_clock.Advance(TimeSpan.FromTicks(1));
		string due = transport.ReadAvailable();

		// Assert
		Assert.Equal(string.Empty, early);
		Assert.Equal(ANSWER, due);
	}

	/// <summary>
	/// Verifies that a reader and a writer that overlap do not corrupt the text that is held back: while one task writes a faulted line many times, another waits for data, reads and advances the clock, and the device itself says something at the same time (text that the
	/// wrapped transport makes readable between writes, which the writer and the reader both take); when all are done every character has been read exactly once. Without the lock that guards the queue and the flags the two callers enqueue and dequeue on the same queue at once,
	/// and text is lost or doubled, or a call throws.
	/// </summary>
	[Fact(Timeout = 60_000)]
	public async Task ReaderAndWriter_ThatOverlap_ReadEveryHeldAnswerExactlyOnce()
	{
		// Arrange
		const int WRITES = 20_000;
		const int CHATTER = 20_000;
		BusyTransport inner = new();
		FaultInjectingTransport transport = new(inner, FaultPlan.Empty.Delay("w", TimeSpan.FromTicks(1)), _clock);
		StringBuilder read = new();
		bool writing = true;
		CancellationToken token = TestContext.Current.CancellationToken;

		// Act
		Task writer = Task.Run(async () =>
		{
			for (int index = 0; index < WRITES; index++)
			{
				await transport.WriteAsync("w\r", token);
			}

			Volatile.Write(ref writing, false);
		}, token);
		Task reader = Task.Run(async () =>
		{
			while (Volatile.Read(ref writing))
			{
				_ = await transport.WaitForDataAsync(TimeSpan.Zero, token);
				_ = read.Append(transport.ReadAvailable());
				_clock.Advance(TimeSpan.FromTicks(1));
			}
		}, token);
		Task device = Task.Run(() =>
		{
			for (int index = 0; index < CHATTER; index++)
			{
				inner.Emit("y");
			}
		}, token);
		await Task.WhenAll(writer, reader, device);
		_clock.Advance(TimeSpan.FromTicks(1));
		_ = read.Append(transport.ReadAvailable());

		// Assert
		string text = read.ToString();
		Assert.Equal((WRITES, CHATTER, WRITES + CHATTER), (text.Count(static character => character == 'x'), text.Count(static character => character == 'y'), text.Length));
	}

	// A wrapped transport that is safe to write to and read from at the same time: each write makes one character readable, and the device can say more at any moment.
	private sealed class BusyTransport : IDeviceTransport
	{
		private readonly Lock _gate = new();

		private string _readable = string.Empty;

		public bool IsAlive => true;

		public void Emit(string text)
		{
			lock (_gate)
			{
				_readable += text;
			}
		}

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
		{
			lock (_gate)
			{
				_readable += "x";
			}

			return ValueTask.CompletedTask;
		}

		public string ReadAvailable()
		{
			lock (_gate)
			{
				string text = _readable;
				_readable = string.Empty;
				return text;
			}
		}

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	// A wrapped transport that has nothing to read until it is waited on: the text arrives during the wait.
	private sealed class ArrivingTransport : IDeviceTransport
	{
		private string _readable = string.Empty;

		public bool IsAlive => true;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public string ReadAvailable()
		{
			string text = _readable;
			_readable = string.Empty;
			return text;
		}

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
		{
			_readable = "arrived";
			return ValueTask.FromResult(true);
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
