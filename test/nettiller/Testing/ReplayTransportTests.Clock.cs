// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class ReplayTransportTests
{
	private const string FUSE = "Fake time ran past the fuse limit: a wait loop in the code under test is not terminating.";

	#region The clock

	/// <summary>
	/// Verifies that a wait advances the clock exactly to the next recorded read and never past it, whatever the timeout is, and reports data: the second read is reached at its own offset, not at the end of the timeout.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_WithARecordedReadWithinTheTimeout_AdvancesTheClockExactlyToIt()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(250, "one"), R(400, "two")]);

		// Act
		bool first = await transport.WaitForDataAsync(TimeSpan.FromSeconds(10), Ct);
		TimeSpan atTheFirst = _time.Elapsed;
		string firstRead = transport.ReadAvailable();
		bool second = await transport.WaitForDataAsync(TimeSpan.FromSeconds(10), Ct);
		TimeSpan atTheSecond = _time.Elapsed;
		string secondRead = transport.ReadAvailable();

		// Assert
		Assert.True(first);
		Assert.Equal(TimeSpan.FromMilliseconds(250), atTheFirst);
		Assert.Equal("one", firstRead);
		Assert.True(second);
		Assert.Equal(TimeSpan.FromMilliseconds(400), atTheSecond);
		Assert.Equal("two", secondRead);
	}

	/// <summary>
	/// Verifies the boundary of the timeout: a read due exactly when the timeout ends is reached and reported, and a read due one tick later is not, so the wait advances the clock by the whole timeout, reports no data, and the next wait of one tick finds the read.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_WithAReadDueAtTheTimeoutAndOneDueAfterIt_ReachesTheFirstOnlyAndLosesNothing()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(1000, "on time"), R(2000, "late")]);
		TimeSpan oneTick = TimeSpan.FromTicks(1);

		// Act
		bool onTime = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		TimeSpan atTheTimeout = _time.Elapsed;
		string onTimeRead = transport.ReadAvailable();
		bool beforeTheLate = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(999) + (oneTick * 9999), Ct);
		TimeSpan afterTheShortWait = _time.Elapsed;
		bool found = await transport.WaitForDataAsync(oneTick, Ct);

		// Assert
		Assert.True(onTime);
		Assert.Equal(TimeSpan.FromSeconds(1), atTheTimeout);
		Assert.Equal("on time", onTimeRead);
		Assert.False(beforeTheLate);
		Assert.Equal(TimeSpan.FromSeconds(2) - oneTick, afterTheShortWait);
		Assert.True(found);
		Assert.Equal(TimeSpan.FromSeconds(2), _time.Elapsed);
		Assert.Equal("late", transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a read that is due already is reported without moving the clock, whatever the timeout is, and that a read that the clock passed by other means is readable without a wait.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_WithAReadThatIsDue_ReportsItWithoutMovingTheClock()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(0, "banner"), R(500, "later")]);

		// Act
		bool due = await transport.WaitForDataAsync(TimeSpan.FromSeconds(30), Ct);
		TimeSpan afterTheWait = _time.Elapsed;
		string banner = transport.ReadAvailable();
		_time.Advance(TimeSpan.FromSeconds(2));
		string later = transport.ReadAvailable();

		// Assert
		Assert.True(due);
		Assert.Equal(TimeSpan.Zero, afterTheWait);
		Assert.Equal("banner", banner);
		Assert.Equal("later", later);
	}

	/// <summary>
	/// Verifies that a wait with no read due within the timeout advances the clock by the timeout and reports no data, and that a wait of zero does not move the clock at all.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_WithNothingDue_AdvancesByTheTimeoutAndAZeroTimeoutDoesNotWait()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(5000, "much later")]);

		// Act
		bool none = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(250), Ct);
		TimeSpan afterTheWait = _time.Elapsed;
		bool zero = await transport.WaitForDataAsync(TimeSpan.Zero, Ct);

		// Assert
		Assert.False(none);
		Assert.Equal(TimeSpan.FromMilliseconds(250), afterTheWait);
		Assert.False(zero);
		Assert.Equal(TimeSpan.FromMilliseconds(250), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a wait without a limit (a negative timeout, as <see cref="Timeout.InfiniteTimeSpan"/>) waits one hour of the clock when nothing is due, and stops at a read that is due sooner.
	/// </summary>
	/// <param name="timeoutMilliseconds">The timeout in milliseconds; a negative one waits without a limit.</param>
	/// <param name="readAtMinutes">When the only recorded read is due, in minutes, or zero for none.</param>
	/// <param name="expectedMinutes">The minutes that the clock is expected to have run.</param>
	/// <param name="expectedData">Whether the wait is expected to report data.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(-1, 0, 60, false)]
	[InlineData(-100, 0, 60, false)]
	[InlineData(-1, 30, 30, true)]
	[InlineData(-1, 90, 60, false)]
	public async Task WaitForDataAsync_WithoutALimit_WaitsOneHourOrUntilTheNextRead(int timeoutMilliseconds, int readAtMinutes, int expectedMinutes, bool expectedData)
	{
		// Arrange
		ReplayTransport transport = readAtMinutes == 0 ? Open(ReplayMode.Strict, [W(10, "x\n")]) : Open(ReplayMode.Strict, [R(readAtMinutes * 60_000, "read")]);

		// Act
		bool data = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(timeoutMilliseconds), Ct);

		// Assert
		Assert.Equal(expectedData, data);
		Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that the distance between a read and the write it follows is kept in whole: the read is due that long after the write was accepted, on the clock as it is then, not at the recorded offset, however late the session wrote.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_AfterTheClockMovedOn_DuesTheAnswerAtTheRecordedDistanceFromTheWrite()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(1000, "a\n"), R(1300, "A\n")]);
		_time.Advance(TimeSpan.FromMinutes(5));

		// Act
		await transport.WriteAsync("a\n", Ct);
		bool early = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(299), Ct);
		bool onTime = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(1), Ct);

		// Assert
		Assert.False(early);
		Assert.True(onTime);
		Assert.Equal(TimeSpan.FromMinutes(5) + TimeSpan.FromMilliseconds(300), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a leading read is due at its recorded offset from the creation of the transport and not from the time of the clock, when the clock had run before the transport was created.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_OnATransportCreatedLate_DuesTheLeadingReadFromItsCreation()
	{
		// Arrange
		_time.Advance(TimeSpan.FromMinutes(5));
		ReplayTransport transport = Open(ReplayMode.Strict, [R(400, "banner")]);

		// Act
		bool data = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.True(data);
		Assert.Equal(TimeSpan.FromMinutes(5) + TimeSpan.FromMilliseconds(400), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that reads that are due at the same time are delivered in the order in which they were recorded, however many there are: a banner recorded in five pieces at one offset, and an answer recorded in five pieces at one distance from its write.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_WithSeveralReadsDueAtTheSameTime_DeliversThemInTheRecordedOrder()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(100, "1"), R(100, "2"), R(100, "3"), R(100, "4"), R(100, "5"), W(200, "go\n"), R(300, "a"), R(300, "b"), R(300, "c"), R(300, "d"), R(300, "e")]);

		// Act
		bool banner = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		string bannerText = transport.ReadAvailable();
		string answer = await SayAsync(transport, "go\n");

		// Assert
		Assert.True(banner);
		Assert.Equal("12345", bannerText);
		Assert.Equal("abcde", answer);
	}

	/// <summary>
	/// Verifies that a wait that starts after the clock was moved past a due read, by the test and not by the transport, returns that read at once, without moving the clock again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_AfterTheClockMovedPastADueRead_ReturnsItAtOnceWithoutMovingTheClock()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(100, "x")]);
		_time.Advance(TimeSpan.FromSeconds(1));

		// Act
		bool data = await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct);

		// Assert
		Assert.True(data);
		Assert.Equal(TimeSpan.FromSeconds(1), _time.Elapsed);
		Assert.Equal("x", transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a read that is recorded at the offset of the write it follows, or earlier than that write (offsets that do not grow), is due at once when the write is complete, and that reads are delivered in the order of their due times: the earlier one first.
	/// </summary>
	/// <param name="firstOffset">The offset of the first recorded read, in milliseconds.</param>
	/// <param name="secondOffset">The offset of the second recorded read, in milliseconds.</param>
	/// <param name="expected">The text that is expected to be readable once the write is complete, without the clock having moved.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(500, 500, "firstsecond")]
	[InlineData(300, 200, "secondfirst")]
	[InlineData(500, 300, "secondfirst")]
	[InlineData(300, 500, "firstsecond")]
	public async Task WriteAsync_WithReadsRecordedAtOrBeforeTheirWrite_MakesThemReadableAtOnceInTheOrderOfTheirDueTimes(int firstOffset, int secondOffset, string expected)
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(500, "go\n"), R(firstOffset, "first"), R(secondOffset, "second")]);

		// Act
		await transport.WriteAsync("go\n", Ct);
		string text = transport.ReadAvailable();

		// Assert
		Assert.Equal(expected, text);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	#endregion

	#region The fuse

	/// <summary>
	/// Verifies the boundary of the fuse: a wait that brings the clock to exactly six hours after the creation of the transport still waits, and the next tick of waiting trips it with the fixed message.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_ThatBringsTheClockToSixHours_StillWaitsAndTheNextTickTripsTheFuse()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "x\n")]);

		// Act
		bool atSixHours = await transport.WaitForDataAsync(TimeSpan.FromHours(6), Ct);
		InvalidOperationException tripped = await Assert.ThrowsAsync<InvalidOperationException>(async () => await transport.WaitForDataAsync(TimeSpan.FromTicks(1), Ct));

		// Assert
		Assert.False(atSixHours);
		Assert.Equal(FUSE, tripped.Message);
		Assert.Equal(TimeSpan.FromHours(6) + TimeSpan.FromTicks(1), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that the six hours are counted from the creation of the transport: a clock that had run for two hours before gives the transport six hours of its own.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_OnATransportCreatedLate_CountsTheFuseFromItsCreation()
	{
		// Arrange
		_time.Advance(TimeSpan.FromHours(2));
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "x\n")]);

		// Act
		bool atSixHours = await transport.WaitForDataAsync(TimeSpan.FromHours(6), Ct);
		InvalidOperationException tripped = await Assert.ThrowsAsync<InvalidOperationException>(async () => await transport.WaitForDataAsync(TimeSpan.FromTicks(1), Ct));

		// Assert
		Assert.False(atSixHours);
		Assert.Equal(FUSE, tripped.Message);
	}

	/// <summary>
	/// Verifies that a wait that jumps to a recorded read after the fuse limit trips it, after moving the clock there, and that a read due exactly at the limit is delivered.
	/// </summary>
	/// <param name="readAtTicks">The offset of the only recorded read, in ticks.</param>
	/// <param name="trips">Whether the wait is expected to trip the fuse.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(216_000_000_000L, false)]
	[InlineData(216_000_000_001L, true)]
	public async Task WaitForDataAsync_ToARecordedReadAtTheFuseLimit_TripsOnlyPastIt(long readAtTicks, bool trips)
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [new TranscriptEntry(TimeSpan.FromTicks(readAtTicks), TranscriptDirection.Read, "late")]);

		// Act
		Task<bool> wait = transport.WaitForDataAsync(TimeSpan.FromHours(10), Ct).AsTask();

		// Assert
		if (trips)
		{
			InvalidOperationException tripped = await Assert.ThrowsAsync<InvalidOperationException>(() => wait);
			Assert.Equal(FUSE, tripped.Message);
			Assert.Equal(TimeSpan.FromTicks(readAtTicks), _time.Elapsed);
		}
		else
		{
			Assert.True(await wait);
			Assert.Equal("late", transport.ReadAvailable());
		}
	}

	/// <summary>
	/// Verifies that two transports on one clock share it: a wait of one moves the clock for the other, which finds its read that is due, and the clock keeps running for both.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_OnTwoTransportsOfOneClock_MovesTheClockForBoth()
	{
		// Arrange
		ReplayTransport first = Open(ReplayMode.Strict, [R(100, "one")]);
		ReplayTransport second = Open(ReplayMode.Strict, [R(100, "two"), R(300, "later")]);

		// Act
		bool data = await first.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct);
		string fromFirst = first.ReadAvailable();
		string fromSecond = second.ReadAvailable();
		bool more = await second.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct);

		// Assert
		Assert.True(data);
		Assert.Equal("one", fromFirst);
		Assert.Equal("two", fromSecond);
		Assert.True(more);
		Assert.Equal(TimeSpan.FromMilliseconds(300), _time.Elapsed);
		Assert.Equal("later", second.ReadAvailable());
	}

	/// <summary>
	/// Verifies that each transport counts its fuse from its own creation on the shared clock: the clock that ran five hours before the second transport was created trips the first one, with a wait of two hours more, and not the second.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_OnTwoTransportsCreatedAtDifferentTimes_TripsEachFuseAtItsOwnDeadline()
	{
		// Arrange
		ReplayTransport first = Open(ReplayMode.Strict, [W(10, "a\n")]);
		_time.Advance(TimeSpan.FromHours(5));
		ReplayTransport second = Open(ReplayMode.Strict, [W(10, "a\n")]);

		// Act
		InvalidOperationException tripped = await Assert.ThrowsAsync<InvalidOperationException>(async () => await first.WaitForDataAsync(TimeSpan.FromHours(2), Ct));
		bool data = await second.WaitForDataAsync(TimeSpan.FromHours(1), Ct);

		// Assert
		Assert.Equal(FUSE, tripped.Message);
		Assert.False(data);
		Assert.Equal(TimeSpan.FromHours(8), _time.Elapsed);
	}

	#endregion
}
