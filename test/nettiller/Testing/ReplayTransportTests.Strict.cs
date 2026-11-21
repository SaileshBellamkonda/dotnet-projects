// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class ReplayTransportTests
{
	#region Strict

	/// <summary>
	/// Verifies that the reads of a recording come back in the recorded order, each after the write it follows and at the recorded distance from it: the banner when the clock reaches its offset, the answer to a write only once the write was written.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_InTheRecordedOrder_ReleasesTheReadsThatFollowEachWriteAtTheRecordedDistance()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(0, "router>"), W(100, "show version\n"), R(150, "Acme OS 1.0\r\n"), R(160, "router>"), W(300, "exit\n"), R(310, "bye\r\n")]);

		// Act
		string banner = transport.ReadAvailable();
		await transport.WriteAsync("show version\n", Ct);
		string beforeTheWait = transport.ReadAvailable();
		bool first = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		TimeSpan atTheFirstRead = _time.Elapsed;
		string firstRead = transport.ReadAvailable();
		bool second = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		TimeSpan atTheSecondRead = _time.Elapsed;
		string secondRead = transport.ReadAvailable();
		string last = await SayAsync(transport, "exit\n");

		// Assert
		Assert.Equal("router>", banner);
		Assert.Equal(string.Empty, beforeTheWait);
		Assert.True(first);
		Assert.Equal(TimeSpan.FromMilliseconds(50), atTheFirstRead);
		Assert.Equal("Acme OS 1.0\r\n", firstRead);
		Assert.True(second);
		Assert.Equal(TimeSpan.FromMilliseconds(60), atTheSecondRead);
		Assert.Equal("router>", secondRead);
		Assert.Equal("bye\r\n", last);
		Assert.Equal(["show version\n", "exit\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that the recorded write is matched on the text as one stream and not call by call: a write cut into pieces elsewhere than the recording cut it is still that write, and the reads follow when the last piece is in.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_CutIntoOtherPiecesThanTheRecordedWrite_IsThatWriteWhenTheLastPieceIsIn()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "show version\n"), R(20, "Acme OS 1.0\r\n")]);

		// Act
		await transport.WriteAsync("show ve", Ct);
		await transport.WriteAsync("rsion", Ct);
		TimeSpan beforeTheLine = _time.Elapsed;
		bool early = await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(100), Ct);
		string answer = await SayAsync(transport, "\n");

		// Assert
		Assert.False(early);
		Assert.Equal(TimeSpan.Zero, beforeTheLine);
		Assert.Equal("Acme OS 1.0\r\n", answer);
		Assert.Equal(["show ve", "rsion", "\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that two recorded writes that a session writes in one call are both complete after it, and that the reads of each are due at their own distance from the time of that call, in the recorded order.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_TwoRecordedWritesInOneCall_ReleasesTheReadsOfBoth()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "a\n"), R(20, "A\n"), W(30, "b\n"), R(45, "B\n")]);

		// Act
		await transport.WriteAsync("a\nb\n", Ct);
		bool first = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		TimeSpan atTheFirst = _time.Elapsed;
		string firstRead = transport.ReadAvailable();
		bool second = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		TimeSpan atTheSecond = _time.Elapsed;
		string secondRead = transport.ReadAvailable();

		// Assert
		Assert.True(first);
		Assert.Equal(TimeSpan.FromMilliseconds(10), atTheFirst);
		Assert.Equal("A\n", firstRead);
		Assert.True(second);
		Assert.Equal(TimeSpan.FromMilliseconds(15), atTheSecond);
		Assert.Equal("B\n", secondRead);
	}

	/// <summary>
	/// Verifies that a write that differs from the recorded one in one character throws a mismatch whose message is the diff, in strict mode, accepts nothing, leaves the channel open, and that the exception names the mode.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_ALineThatDiffers_ThrowsTheDiffAndAcceptsNothing()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "show version\n"), R(20, "Acme OS 1.0\r\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "show verzion\n");

		// Assert
		Assert.Equal("Replay mismatch (strict mode); writes accepted so far: 0.\n- expected: show version\n+ actual:   show verzion\n  first difference at line 1, column 9", mismatch.Message);
		Assert.Equal(ReplayMode.Strict, mismatch.Mode);
		Assert.Empty(transport.Writes);
		Assert.True(transport.IsAlive);
		Assert.Equal(string.Empty, transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies how a mismatch is classified, whichever constructor made it: it is not retriable and it changed nothing on a device, because there is none.
	/// </summary>
	/// <param name="constructor">Which constructor made the exception: <c>none</c>, <c>message</c> or <c>inner</c>.</param>
	[Theory]
	[InlineData("none")]
	[InlineData("message")]
	[InlineData("inner")]
	public void ReplayMismatchException_FromAnyConstructor_IsNotRetriableAndChangedNothing(string constructor)
	{
		// Arrange
		InvalidOperationException inner = new("inner");

		// Act
		ReplayMismatchException exception = constructor switch
		{
			"none" => new ReplayMismatchException(),
			"message" => new ReplayMismatchException("diff"),
			_ => new ReplayMismatchException("diff", inner),
		};

		// Assert
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
		Assert.Equal(ReplayMode.Strict, exception.Mode);
		Assert.Same(constructor == "inner" ? inner : null, exception.InnerException);
		Assert.Equal(constructor == "none" ? new ReplayMismatchException().Message : "diff", exception.Message);
	}

	/// <summary>
	/// Verifies that strict mode is case sensitive and keeps every character: a letter of another case, a missing space and a carriage return before the line feed are each a mismatch.
	/// </summary>
	/// <param name="written">The text that is written.</param>
	/// <param name="expectedLine">The text of the actual line in the diff.</param>
	[Theory]
	[InlineData("Show version\n", "Show version")]
	[InlineData("showversion\n", "showversion")]
	[InlineData("show version\r\n", "show version\\r")]
	[InlineData("show  version\n", "show  version")]
	public async Task WriteAsync_ATextThatDiffersOnlyInCaseOrWhitespaceOrLineEnding_IsAMismatchInStrictMode(string written, string expectedLine)
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "show version\n")]);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, written);

		// Assert
		Assert.Contains("\n+ actual:   " + expectedLine + "\n", mismatch.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the recorded lines in another order are a mismatch at the first line that is written out of order, and that the lines before it were accepted and are counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_TheRecordedLinesInAnotherOrder_ThrowsAtTheLineThatIsOutOfOrder()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "one\n"), W(20, "two\n"), W(30, "three\n")]);
		await transport.WriteAsync("one\n", Ct);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "three\n");

		// Assert
		Assert.Equal("Replay mismatch (strict mode); writes accepted so far: 1.\n- expected: two\n+ actual:   three\n  first difference at line 2, column 2", mismatch.Message);
		Assert.Equal(["one\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that a write after the last recorded write is a mismatch that says nothing more was recorded and points at the line of the write.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_AfterTheLastRecordedWrite_ThrowsThatNothingMoreWasRecorded()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "a\n")]);
		await transport.WriteAsync("a\n", Ct);

		// Act
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "b\n");

		// Assert
		Assert.Equal("Replay mismatch (strict mode); writes accepted so far: 1.\n- expected: (no more writes were recorded)\n+ actual:   b\n  first difference at line 2, column 1", mismatch.Message);
	}

	/// <summary>
	/// Verifies that a recording that holds reads only expects no write at all: the banner is readable and any write is a mismatch.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_OverARecordingOfReadsOnly_ThrowsThatNothingWasRecorded()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(0, "banner\r\n")]);

		// Act
		string banner = transport.ReadAvailable();
		ReplayMismatchException mismatch = await MismatchOfAsync(transport, "x\n");

		// Assert
		Assert.Equal("banner\r\n", banner);
		Assert.Equal("Replay mismatch (strict mode); writes accepted so far: 0.\n- expected: (no more writes were recorded)\n+ actual:   x\n  first difference at line 1, column 1", mismatch.Message);
	}

	/// <summary>
	/// Verifies that a recording that holds writes only is replayed: the writes are accepted in order and nothing is ever readable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_OverARecordingOfWritesOnly_AcceptsTheWritesAndReadsNothing()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "a\n"), W(20, "b\n")]);

		// Act
		await transport.WriteAsync("a\nb\n", Ct);
		bool data = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.False(data);
		Assert.Equal(string.Empty, transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a mismatch is final: the next write throws the same exception object whatever it holds, even the text that the recording expected, nothing is added to the writes, and what was readable before stays readable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_AfterAMismatch_ThrowsTheSameExceptionAgain()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(0, "banner"), W(10, "a\n")]);
		ReplayMismatchException first = await MismatchOfAsync(transport, "b\n");

		// Act
		ReplayMismatchException again = await MismatchOfAsync(transport, "a\n");

		// Assert
		Assert.Same(first, again);
		Assert.Empty(transport.Writes);
		Assert.Equal("banner", transport.ReadAvailable());
	}

	/// <summary>
	/// Verifies that an empty write is accepted and means nothing: it is not listed in the writes and does not disturb the match of what follows it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WriteAsync_WithEmptyText_AcceptsNothingAndLeavesTheStreamAsItWas()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "a\n"), R(20, "A\n")]);

		// Act
		await transport.WriteAsync(string.Empty, Ct);
		string answer = await SayAsync(transport, "a\n");

		// Assert
		Assert.Equal(["a\n"], transport.Writes);
		Assert.Equal("A\n", answer);
	}

	/// <summary>
	/// Verifies that the entries of a recording that are not writes or reads change nothing on the channel: a recorded close and a recorded error, whatever their offset, neither close the channel nor make anything readable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Open_OverARecordingWithAnErrorAndAClose_KeepsTheChannelOpenAfterThem()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "a\n"), Failed(15), R(20, "A\n"), Closed(30)]);

		// Act
		string answer = await SayAsync(transport, "a\n");
		_time.Advance(TimeSpan.FromHours(1));
		bool data = await transport.WaitForDataAsync(TimeSpan.Zero, Ct);

		// Assert
		Assert.Equal("A\n", answer);
		Assert.False(data);
		Assert.True(transport.IsAlive);
	}

	#endregion
}
