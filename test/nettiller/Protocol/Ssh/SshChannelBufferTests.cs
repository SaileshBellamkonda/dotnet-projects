// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The bounded buffer between the thread that receives a channel's data and the code that reads it.
/// </summary>
public sealed class SshChannelBufferTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Bytes_AreReadInOrder_AcrossChunkBoundaries()
	{
		SshChannelBuffer buffer = new(1024);
		Assert.True(buffer.TryWrite([1, 2, 3]));
		Assert.True(buffer.TryWrite([4, 5]));
		Assert.True(buffer.TryWrite([]));
		buffer.Complete();
		byte[] destination = new byte[2];
		List<byte> all = [];

		while (true)
		{
			int read = await buffer.ReadAsync(destination, Ct);
			if (read == 0)
			{
				break;
			}

			all.AddRange(destination.AsSpan(0, read).ToArray());
		}

		Assert.Equal((byte[])[1, 2, 3, 4, 5], all);
	}

	[Fact]
	public async Task Read_WaitsForData_AndWakesWhenItArrives()
	{
		SshChannelBuffer buffer = new(1024);
		ValueTask<int> pending = buffer.ReadAsync(new byte[8], Ct);
		Assert.False(pending.IsCompleted);

		Assert.True(buffer.TryWrite([9, 9]));

		Assert.Equal(2, await pending);
	}

	[Fact]
	public async Task Read_CancelledWhileWaiting_ThrowsOperationCanceled_AndTheBufferStaysUsable()
	{
		SshChannelBuffer buffer = new(1024);
		using CancellationTokenSource cancel = new();
		ValueTask<int> pending = buffer.ReadAsync(new byte[8], cancel.Token);

		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);

		Assert.True(buffer.TryWrite([7]));
		Assert.Equal(1, await buffer.ReadAsync(new byte[8], Ct));
	}

	[Fact]
	public async Task Overflow_DropsTheBacklog_ReportsTheLimit_AndRefusesMore()
	{
		SshChannelBuffer buffer = new(10);
		Assert.True(buffer.TryWrite(new byte[6]));

		Assert.False(buffer.TryWrite(new byte[6]));

		Assert.True(buffer.IsOverflowed);
		Assert.False(buffer.TryWrite([1]));
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(async () => await buffer.ReadAsync(new byte[4], Ct));
		Assert.Equal(10, failure.Limit);
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(async () => await buffer.ReadAsync(new byte[4], Ct));
	}

	[Fact]
	public async Task Reading_FreesRoom_SoTheLimitCountsUnreadBytesOnly()
	{
		SshChannelBuffer buffer = new(10);
		byte[] destination = new byte[10];

		for (int round = 0; round < 50; round++)
		{
			Assert.True(buffer.TryWrite(new byte[8]));
			Assert.Equal(8, await buffer.ReadAsync(destination, Ct));
		}

		Assert.False(buffer.IsOverflowed);
	}

	[Fact]
	public async Task Complete_WithAFailure_DeliversTheQueuedBytesFirst_ThenTheFailure()
	{
		SshChannelBuffer buffer = new(100);
		Assert.True(buffer.TryWrite([1, 2]));
		buffer.Complete(new DeviceConnectionException("lost"));
		byte[] destination = new byte[8];

		Assert.Equal(2, await buffer.ReadAsync(destination, Ct));
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await buffer.ReadAsync(destination, Ct));
		Assert.Equal("lost", failure.Message);
	}

	[Fact]
	public async Task EmptyDestination_ReadsNothing()
	{
		SshChannelBuffer buffer = new(10);

		Assert.Equal(0, await buffer.ReadAsync(Memory<byte>.Empty, Ct));
	}

	[Fact]
	public void MaxBytes_MustBePositive() => _ = Assert.Throws<ArgumentOutOfRangeException>(static () => new SshChannelBuffer(0));

	[Fact]
	public async Task Stream_ReadsThroughTheBuffer_AndWritesThroughTheDelegate()
	{
		SshChannelBuffer buffer = new(100);
		List<byte> written = [];
		using SshChannelStream stream = new(buffer, (data, _) =>
		{
			written.AddRange(data.ToArray());
			return ValueTask.CompletedTask;
		});
		Assert.True(buffer.TryWrite([5, 6, 7]));
		buffer.Complete();
		byte[] destination = new byte[8];

		int read = await stream.ReadAsync(destination, Ct);
		await stream.WriteAsync((byte[])[1, 2], Ct);
		await stream.WriteAsync(((byte[])[3]).AsMemory(), Ct);

		Assert.Equal(3, read);
		Assert.Equal((byte[])[1, 2, 3], written);
		Assert.True(stream.CanRead);
		Assert.True(stream.CanWrite);
		Assert.False(stream.CanSeek);
		_ = Assert.Throws<NotSupportedException>(() => stream.Length);
		_ = Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
	}

	[Fact]
	public void Stream_SynchronousReadAndWrite_BlockOnTheAsyncPath()
	{
		SshChannelBuffer buffer = new(100);
		List<byte> written = [];
		using SshChannelStream stream = new(buffer, (data, _) =>
		{
			written.AddRange(data.ToArray());
			return ValueTask.CompletedTask;
		});
		Assert.True(buffer.TryWrite([5, 6, 7]));
		buffer.Complete();
		byte[] destination = new byte[8];

		stream.Write([1, 2], 0, 2);
		stream.Write(((byte[])[3]).AsSpan());
		int read = stream.Read(destination, 0, destination.Length);
		int end = stream.Read(destination.AsSpan());

		Assert.Equal((byte[])[1, 2, 3], written);
		Assert.Equal(3, read);
		Assert.Equal(0, end);
	}

	[Fact]
	public async Task Stream_WithoutAWriteDelegate_IsReadOnly()
	{
		SshChannelBuffer buffer = new(100);
		using SshChannelStream stream = new(buffer, null);

		Assert.False(stream.CanWrite);
		_ = await Assert.ThrowsAsync<NotSupportedException>(async () => await stream.WriteAsync(new byte[1], Ct));
	}
}
