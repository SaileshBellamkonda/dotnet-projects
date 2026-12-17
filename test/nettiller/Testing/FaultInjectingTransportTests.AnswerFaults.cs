// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class FaultInjectingTransportTests
{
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
}
