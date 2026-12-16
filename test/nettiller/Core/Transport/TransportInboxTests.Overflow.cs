// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class TransportInboxTests
{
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
