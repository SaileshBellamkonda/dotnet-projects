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
}
