// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="TransportInbox"/>: ordering, decoding, and how waits end.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportInboxTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

	private TransportInbox NewInbox() => new(Encoding.UTF8, _time);

	private TransportInbox NewInbox(int maxQueuedChars) => new(Encoding.UTF8, _time, maxQueuedChars);

	#region Push and ReadAvailable

	/// <summary>
	/// Verifies that chunks are returned as one string in the order they were pushed and that a drain empties the inbox.
	/// </summary>
	[Fact]
	public void ReadAvailable_AfterSeveralPushes_ReturnsEverythingInOrderOnce()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		inbox.Push(Bytes("router"));
		inbox.Push(Bytes("#"));
		inbox.Push(Bytes(" show version\r\n"));

		// Act
		string first = inbox.ReadAvailable();
		string second = inbox.ReadAvailable();

		// Assert
		Assert.Equal("router# show version\r\n", first);
		Assert.Equal(string.Empty, second);
	}

	/// <summary>
	/// Verifies that reading an empty inbox returns the empty string without waiting.
	/// </summary>
	[Fact]
	public void ReadAvailable_WhenNothingWasPushed_ReturnsEmptyString()
	{
		// Arrange
		TransportInbox inbox = NewInbox();

		// Act
		string text = inbox.ReadAvailable();

		// Assert
		Assert.Equal(string.Empty, text);
	}

	/// <summary>
	/// Verifies that a multi-byte character split across two pushes is reassembled by the stateful decoder.
	/// </summary>
	[Fact]
	public void Push_WithMultiByteCharacterSplitAcrossChunks_ReassemblesTheCharacter()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		byte[] euro = Bytes("€");

		// Act
		inbox.Push(Bytes("cost ").Concat(euro.Take(1)).ToArray());
		inbox.Push(euro.Skip(1).Concat(Bytes(" 5")).ToArray());
		string text = inbox.ReadAvailable();

		// Assert
		Assert.Equal("cost € 5", text);
	}

	/// <summary>
	/// Verifies that a chunk that decodes to nothing yet (the first byte of a character) is not queued, so a wait never
	/// reports data that <see cref="TransportInbox.ReadAvailable"/> cannot return.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithOnlyAPartialCharacterPushed_DoesNotReportData()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		inbox.Push(Bytes("€").Take(1).ToArray());

		// Act
		bool hasData = await inbox.WaitForDataAsync(TimeSpan.Zero, Ct);

		// Assert
		Assert.False(hasData);
		Assert.Equal(string.Empty, inbox.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a chunk holding only the lead byte of a multi-byte character is remembered by the decoder: the next chunk completes the
	/// character instead of decoding to replacement characters.
	/// </summary>
	[Fact]
	public void Push_WithLoneLeadByteThenTheRestOfTheCharacter_ReassemblesTheCharacter()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		byte[] euro = Bytes("€");

		// Act
		inbox.Push(euro.AsSpan(0, 1));
		inbox.Push(euro.AsSpan(1));
		string text = inbox.ReadAvailable();

		// Assert
		Assert.Equal("€", text);
	}

	/// <summary>
	/// Verifies that a four-byte character delivered one byte per chunk (every chunk but the last decodes to nothing yet) survives intact.
	/// </summary>
	[Fact]
	public void Push_WithAFourByteCharacterDeliveredOneByteAtATime_ReassemblesTheCharacter()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		byte[] smiley = Bytes("a😀b");

		// Act
		foreach (byte value in smiley)
		{
			inbox.Push([value]);
		}

		string text = inbox.ReadAvailable();

		// Assert
		Assert.Equal("a😀b", text);
	}

	/// <summary>
	/// Verifies that an empty push is ignored.
	/// </summary>
	[Fact]
	public async Task Push_WithEmptySpan_QueuesNothing()
	{
		// Arrange
		TransportInbox inbox = NewInbox();

		// Act
		inbox.Push(ReadOnlySpan<byte>.Empty);

		// Assert
		Assert.False(await inbox.WaitForDataAsync(TimeSpan.Zero, Ct));
	}

	#endregion

	#region WaitForDataAsync

	/// <summary>
	/// Verifies that a wait returns true at once when text is already queued and leaves the text readable.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithQueuedText_ReturnsTrueAndKeepsTheText()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		inbox.Push(Bytes("login:"));

		// Act
		bool hasData = await inbox.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct);

		// Assert
		Assert.True(hasData);
		Assert.Equal("login:", inbox.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a pending wait is woken by data pushed later.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WhenTextArrivesLater_CompletesWithTrue()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		ValueTask<bool> wait = inbox.WaitForDataAsync(TimeSpan.FromSeconds(30), Ct);
		Assert.False(wait.IsCompleted);

		// Act
		inbox.Push(Bytes("router#"));

		// Assert
		Assert.True(await wait);
		Assert.Equal("router#", inbox.ReadAvailable());
	}

	/// <summary>
	/// Verifies that the timeout is measured by the time provider: the wait ends with false when the fake clock reaches it.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WhenTheTimeoutElapses_ReturnsFalse()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		ValueTask<bool> wait = inbox.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct);
		Assert.False(wait.IsCompleted);

		// Act
		_time.Advance(TimeSpan.FromSeconds(4));
		Assert.False(wait.IsCompleted);
		_time.Advance(TimeSpan.FromSeconds(1));

		// Assert
		Assert.False(await wait);
	}

	/// <summary>
	/// Verifies that a zero timeout does not wait.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithZeroTimeoutAndNoData_ReturnsFalseImmediately()
	{
		// Arrange
		TransportInbox inbox = NewInbox();

		// Act
		bool hasData = await inbox.WaitForDataAsync(TimeSpan.Zero, Ct);

		// Assert
		Assert.False(hasData);
	}

	/// <summary>
	/// Verifies the documented range of the timeout: a timeout of zero or less, also <see cref="Timeout.InfiniteTimeSpan"/>, does not wait (it reports queued text and otherwise returns false at once), and a timeout above the
	/// range of the time source throws when the call has to wait.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitForDataAsync_WithATimeoutOutsideTheRangeOfAWait_DoesNotWaitOrThrowsAsDocumented()
	{
		// Arrange
		TransportInbox inbox = NewInbox();

		// Act
		bool infinite = await inbox.WaitForDataAsync(Timeout.InfiniteTimeSpan, Ct);
		bool negative = await inbox.WaitForDataAsync(TimeSpan.FromSeconds(-5), Ct);
		inbox.Push(Bytes("queued"));
		bool infiniteWithText = await inbox.WaitForDataAsync(Timeout.InfiniteTimeSpan, Ct);
		_ = inbox.ReadAvailable();

		// Assert
		Assert.False(infinite);
		Assert.False(negative);
		Assert.True(infiniteWithText);
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await inbox.WaitForDataAsync(TimeSpan.FromMilliseconds(uint.MaxValue), Ct));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await inbox.WaitForDataAsync(TimeSpan.MaxValue, Ct));
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that cancelling the caller's token surfaces as a cancellation, not as a timeout.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WhenTheCallerCancels_ThrowsOperationCanceledException()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		using CancellationTokenSource cancellation = new();
		ValueTask<bool> wait = inbox.WaitForDataAsync(TimeSpan.FromSeconds(30), cancellation.Token);

		// Act
		await cancellation.CancelAsync();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await wait);
	}

	/// <summary>
	/// Verifies that an already cancelled token fails before waiting.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WithCancelledToken_ThrowsOperationCanceledException()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await inbox.WaitForDataAsync(TimeSpan.FromSeconds(1), cancellation.Token));
	}

	#endregion

	#region Complete

	/// <summary>
	/// Verifies the close contract: text queued before the close stays readable, then waits return false immediately.
	/// </summary>
	[Fact]
	public async Task Complete_WithQueuedText_KeepsItReadableThenWaitsReturnFalse()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		inbox.Push(Bytes("logout\r\n"));
		inbox.Complete();

		// Act
		bool beforeDrain = await inbox.WaitForDataAsync(TimeSpan.FromSeconds(30), Ct);
		string text = inbox.ReadAvailable();
		bool afterDrain = await inbox.WaitForDataAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.True(beforeDrain);
		Assert.Equal("logout\r\n", text);
		Assert.False(afterDrain);
		Assert.True(inbox.IsCompleted);
	}

	/// <summary>
	/// Verifies that a wait that is already pending ends with false when the inbox is closed, without any time passing.
	/// </summary>
	[Fact]
	public async Task Complete_WhileAWaitIsPending_EndsTheWaitWithFalse()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		ValueTask<bool> wait = inbox.WaitForDataAsync(TimeSpan.FromMinutes(10), Ct);
		Assert.False(wait.IsCompleted);

		// Act
		inbox.Complete();

		// Assert
		Assert.False(await wait);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that data pushed after the close is discarded and closing twice is harmless.
	/// </summary>
	[Fact]
	public async Task Push_AfterComplete_IsDiscarded()
	{
		// Arrange
		TransportInbox inbox = NewInbox();
		inbox.Complete();
		inbox.Complete();

		// Act
		inbox.Push(Bytes("late"));

		// Assert
		Assert.False(await inbox.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct));
		Assert.Equal(string.Empty, inbox.ReadAvailable());
	}

	/// <summary>
	/// Verifies that text pushed after the close counts nothing against the limit: the backlog that was queued before the close stays readable and the inbox does not overflow, also when the backlog is within one
	/// chunk of the limit (the receive thread of a transport that was aborted can still be pushing what the wire library holds).
	/// </summary>
	[Fact]
	public async Task Push_AfterCompleteWithABacklogNearTheLimit_CountsNothingAndKeepsTheBacklogReadable()
	{
		// Arrange
		TransportInbox inbox = NewInbox(10);
		inbox.Push(Bytes("12345678"));
		inbox.Complete();

		// Act
		inbox.Push(Bytes("abc"));
		inbox.Push(Bytes("def"));

		// Assert
		Assert.False(inbox.IsOverflowed);
		Assert.True(await inbox.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct));
		Assert.Equal("12345678", inbox.ReadAvailable());
		Assert.False(await inbox.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct));
		Assert.Equal(string.Empty, inbox.ReadAvailable());
	}

	/// <summary>
	/// Verifies that a chunk pushed after the close that is larger than the whole limit is discarded like any other late chunk: it is not an overflow, because nothing was queued.
	/// </summary>
	[Fact]
	public async Task Push_AfterCompleteWithAChunkLargerThanTheLimit_IsDiscardedWithoutAnOverflow()
	{
		// Arrange
		TransportInbox inbox = NewInbox(4);
		inbox.Complete();

		// Act
		inbox.Push(Bytes("larger than the limit"));

		// Assert
		Assert.False(inbox.IsOverflowed);
		Assert.False(await inbox.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct));
		Assert.Equal(string.Empty, inbox.ReadAvailable());
	}

	/// <summary>
	/// Verifies that the text a closed inbox refused is not left in the count: after the backlog was read, an inbox that keeps being pushed to stays within its limit and never reports an overflow.
	/// </summary>
	[Fact]
	public void Push_AfterCompleteAndADrain_NeverOverflowsHoweverMuchIsPushed()
	{
		// Arrange
		TransportInbox inbox = NewInbox(10);
		inbox.Push(Bytes("1234"));
		inbox.Complete();
		Assert.Equal("1234", inbox.ReadAvailable());

		// Act
		for (int round = 0; round < 20; round++)
		{
			inbox.Push(Bytes("0123456789"));
		}

		// Assert
		Assert.False(inbox.IsOverflowed);
		Assert.Equal(string.Empty, inbox.ReadAvailable());
	}

	#endregion

	#region Overflow

	/// <summary>
	/// Verifies that text pushed beyond the limit is not kept: the next read fails with a <see cref="DeviceOutputLimitExceededException"/> (a
	/// <see cref="DeviceReadException"/>) that carries and names the limit and none of the output.
	/// </summary>
	[Fact]
	public void ReadAvailable_WhenMoreTextWasPushedThanTheLimit_ThrowsWithoutQuotingTheOutput()
	{
		// Arrange
		TransportInbox inbox = NewInbox(10);
		inbox.Push(Bytes("0123456789"));

		// Act
		inbox.Push(Bytes("topsecret"));
		DeviceOutputLimitExceededException exception = Assert.Throws<DeviceOutputLimitExceededException>(inbox.ReadAvailable);

		// Assert
		Assert.True(inbox.IsOverflowed);
		Assert.Equal(10, exception.Limit);
		Assert.Contains("10", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("topsecret", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("0123456789", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an overflowed inbox stays failed: later reads throw again, later bytes are dropped, and a close does not turn the failure into a
	/// clean end of the channel.
	/// </summary>
	[Fact]
	public async Task ReadAvailable_AfterAnOverflow_KeepsThrowingAndDropsLaterBytes()
	{
		// Arrange
		TransportInbox inbox = NewInbox(4);
		inbox.Push(Bytes("overflowing"));

		// Act
		inbox.Push(Bytes("ok"));
		inbox.Complete();

		// Assert
		Assert.Throws<DeviceOutputLimitExceededException>(inbox.ReadAvailable);
		Assert.Throws<DeviceOutputLimitExceededException>(inbox.ReadAvailable);
		Assert.True(await inbox.WaitForDataAsync(TimeSpan.FromSeconds(30), Ct));
	}

	/// <summary>
	/// Verifies that a wait that is already pending wakes up with true when the inbox overflows, without any time passing, so the reader learns of the failure.
	/// </summary>
	[Fact]
	public async Task WaitForDataAsync_WhenTheInboxOverflowsWhileWaiting_CompletesWithTrue()
	{
		// Arrange
		TransportInbox inbox = NewInbox(3);
		ValueTask<bool> wait = inbox.WaitForDataAsync(TimeSpan.FromMinutes(10), Ct);
		Assert.False(wait.IsCompleted);

		// Act
		inbox.Push(Bytes("too long"));

		// Assert
		Assert.True(await wait);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
		Assert.Throws<DeviceOutputLimitExceededException>(inbox.ReadAvailable);
	}

	/// <summary>
	/// Verifies that only text that has not been read counts against the limit: a reader that keeps up never overflows the inbox.
	/// </summary>
	[Fact]
	public void Push_WhenTheReaderKeepsUp_NeverOverflows()
	{
		// Arrange
		TransportInbox inbox = NewInbox(10);

		// Act
		string all = string.Empty;
		for (int round = 0; round < 50; round++)
		{
			inbox.Push(Bytes("0123456789"));
			all += inbox.ReadAvailable();
		}

		// Assert
		Assert.False(inbox.IsOverflowed);
		Assert.Equal(500, all.Length);
	}

	/// <summary>
	/// Verifies that a limit below 1 is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithNoRoomForText_Throws()
	{
		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => NewInbox(0));
	}

	/// <summary>
	/// Verifies that the public constructor refuses a missing encoding or time provider before it reads the limit.
	/// </summary>
	[Fact]
	public void Constructor_WithNullArguments_Throws()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => new TransportInbox(null!, _time, 0));
		Assert.Throws<ArgumentNullException>(() => new TransportInbox(Encoding.UTF8, null!, 0));
	}

	#endregion
}
