// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

public sealed partial class ReplayTransportTests
{
	#region The channel

	/// <summary>
	/// Verifies that a token that is cancelled before a wait throws before the clock moves, and that a token that is cancelled before a write throws before anything is accepted, even for a write that the recording does not expect.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsyncAndWriteAsync_WithACancelledToken_ThrowBeforeAnythingHappens()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "a\n"), R(20, "A\n")]);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), cancelled.Token));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.WriteAsync("unexpected\n", cancelled.Token));
		string answer = await SayAsync(transport, "a\n");

		// Assert
		Assert.Equal("A\n", answer);
		Assert.Equal(["a\n"], transport.Writes);
		Assert.Equal(TimeSpan.FromMilliseconds(10), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that the transport is alive after it was created, that disposing it ends it, that it can be disposed again and from several threads at once, and that after the disposal a wait answers false at once without moving the clock, a read is empty and a write fails.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_EndsTheChannelAndMayBeCalledAgainAndConcurrently()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "a\n")]);
		bool before = transport.IsAlive;

		// Act
		await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => transport.DisposeAsync().AsTask(), Ct)));
		await transport.DisposeAsync();
		bool data = await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct);
		ObjectDisposedException disposed = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await transport.WriteAsync("a\n", Ct));

		// Assert
		Assert.True(before);
		Assert.False(transport.IsAlive);
		Assert.False(data);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
		Assert.Equal(string.Empty, transport.ReadAvailable());
		Assert.Equal("GoldBull.NetTiller.Testing.ReplayTransport", disposed.ObjectName);
	}

	/// <summary>
	/// Verifies that a device that closes the channel ends it: text that is readable stays readable, text that was still to arrive never arrives, a wait with nothing readable answers false at once without moving the clock, and a write fails with the fixed connection failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Close_KeepsWhatIsReadableDropsWhatWasStillToComeAndFailsWrites()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(0, "banner"), R(900, "never")]);
		transport.EmitAfter(TimeSpan.FromSeconds(1), "also never");
		transport.Emit("now");

		// Act
		transport.Close();
		transport.Close();
		transport.Emit("after the close");
		string readable = transport.ReadAvailable();
		bool data = await transport.WaitForDataAsync(TimeSpan.FromHours(1), Ct);
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync("x\n", Ct));

		// Assert
		Assert.Equal("bannernow", readable);
		Assert.False(data);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
		Assert.False(transport.IsAlive);
		Assert.Equal("The replayed device closed the channel.", failure.Message);
	}

	/// <summary>
	/// Verifies that a read of the recording that is due when the device closes the channel is still readable after the close, and that one that is not yet due is not.
	/// </summary>
	[Fact]
	public void Close_WithARecordedReadThatIsDue_KeepsItReadable()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(0, "banner"), R(900, "never")]);

		// Act
		transport.Close();
		_time.Advance(TimeSpan.FromSeconds(2));
		string readable = transport.ReadAvailable();

		// Assert
		Assert.Equal("banner", readable);
	}

	/// <summary>
	/// Verifies that the delay of a text that the device sends later is counted from the time of the call on the clock as it is then.
	/// </summary>
	[Fact]
	public void EmitAfter_OnAClockThatHasMovedOn_CountsTheDelayFromTheCall()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [W(10, "x\n")]);
		_time.Advance(TimeSpan.FromSeconds(1));
		transport.EmitAfter(TimeSpan.FromMilliseconds(100), "later");

		// Act
		string early = transport.ReadAvailable();
		_time.Advance(TimeSpan.FromMilliseconds(99));
		string almost = transport.ReadAvailable();
		_time.Advance(TimeSpan.FromMilliseconds(1));
		string due = transport.ReadAvailable();

		// Assert
		Assert.Equal(string.Empty, early);
		Assert.Equal(string.Empty, almost);
		Assert.Equal("later", due);
	}

	/// <summary>
	/// Verifies that a close ends a wait that is made after it even when the clock would have reached a read that was dropped, and that data that was readable before the close is reported by the wait before it reports the end.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_AfterAClose_ReportsTheReadableTextOnceAndThenTheEnd()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(500, "never")]);
		transport.Emit("farewell");
		transport.Close();

		// Act
		bool first = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		string text = transport.ReadAvailable();
		bool second = await transport.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);

		// Assert
		Assert.True(first);
		Assert.Equal("farewell", text);
		Assert.False(second);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that text that the device sends of its own accord is readable at once when it is emitted, and after its delay when it is emitted with one, in the order of the delays and then of the calls, together with what the recording delivers.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EmitAndEmitAfter_MakeTextReadableAtTheirTimeInOrder()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(200, "recorded")]);
		transport.EmitAfter(TimeSpan.FromMilliseconds(300), "third");
		transport.EmitAfter(TimeSpan.FromMilliseconds(100), "first");
		transport.EmitAfter(TimeSpan.FromMilliseconds(100), "second");
		transport.Emit(string.Empty);
		transport.EmitAfter(TimeSpan.FromMilliseconds(50), string.Empty);
		transport.Emit("now");

		// Act
		string atOnce = transport.ReadAvailable();
		_time.Advance(TimeSpan.FromMilliseconds(100));
		string afterOneHundred = transport.ReadAvailable();
		_time.Advance(TimeSpan.FromMilliseconds(100));
		string afterTwoHundred = transport.ReadAvailable();
		bool data = await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct);
		string rest = transport.ReadAvailable();

		// Assert
		Assert.Equal("now", atOnce);
		Assert.Equal("firstsecond", afterOneHundred);
		Assert.Equal("recorded", afterTwoHundred);
		Assert.True(data);
		Assert.Equal(TimeSpan.FromMilliseconds(300), _time.Elapsed);
		Assert.Equal("third", rest);
	}

	/// <summary>
	/// Verifies that the text that is readable is bounded: more unread text than the limit fails the read with the limit in the exception and no text in its message, text of exactly the limit is delivered, and recorded reads count like emitted text.
	/// </summary>
	/// <param name="source">Where the text comes from: <c>emit</c> or <c>recording</c>.</param>
	[Theory]
	[InlineData("emit")]
	[InlineData("recording")]
	public void ReadAvailable_WithMoreTextThanTheLimit_FailsWithTheLimitAndNoText(string source)
	{
		// Arrange
		ReplayTransport transport = source == "emit" ? Open(ReplayMode.Strict, [W(10, "x\n")], limit: 8) : Open(ReplayMode.Strict, [R(0, "SECRET123456")], limit: 8);
		if (source == "emit")
		{
			transport.Emit("SECRET");
			transport.Emit("123456");
		}

		// Act
		DeviceOutputLimitExceededException exceeded = Assert.Throws<DeviceOutputLimitExceededException>(transport.ReadAvailable);

		// Assert
		Assert.Equal(8, exceeded.Limit);
		Assert.DoesNotContain("SECRET", exceeded.Message, StringComparison.Ordinal);
		Assert.False(transport.IsAlive);
	}

	/// <summary>
	/// Verifies that text of exactly the limit is delivered whole.
	/// </summary>
	[Fact]
	public void ReadAvailable_WithTextOfExactlyTheLimit_DeliversIt()
	{
		// Arrange
		ReplayTransport transport = Open(ReplayMode.Strict, [R(0, "12345678")], limit: 8);

		// Act
		string text = transport.ReadAvailable();

		// Assert
		Assert.Equal("12345678", text);
	}

	#endregion
}
