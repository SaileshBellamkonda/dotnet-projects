// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these tests are of its in-memory implementation.

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests <see cref="InMemoryChannelPair"/>: the two directions, half-close, the buffer limit, latency on the manual clock, the end and
/// the loss of a channel and each fault of <see cref="ChannelFaultPlan"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryChannelPairTests
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task BytesWrittenOnOneSide_AreReadOnTheOtherInOrder()
	{
		await using InMemoryChannelPair pair = new();

		await WriteAsync(pair.Channel.Stream, "one ");
		await WriteAsync(pair.Channel.Stream, "two");
		await WriteAsync(pair.ServerStream, "three ");
		await WriteAsync(pair.ServerStream, "four");
		await pair.Channel.CompleteWritingAsync(Token);
		pair.CompleteServerWriting();

		Assert.Equal("one two", await ReadToEndAsync(pair.ServerStream));
		Assert.Equal("three four", await ReadToEndAsync(pair.Channel.Stream));
	}

	[Fact]
	public async Task CompleteWriting_EndsThePeersRead_AndTheOtherDirectionStaysOpen()
	{
		await using InMemoryChannelPair pair = new();

		await pair.Channel.CompleteWritingAsync(Token);
		await pair.Channel.CompleteWritingAsync(Token);
		await WriteAsync(pair.ServerStream, "still open");
		pair.CompleteServerWriting();

		Assert.Equal(string.Empty, await ReadToEndAsync(pair.ServerStream));
		Assert.Equal("still open", await ReadToEndAsync(pair.Channel.Stream));
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(pair.Channel.Stream, "late"));
	}

	[Fact]
	public async Task UnreadDataPastTheLimit_ClosesTheChannel_AndTheNextReadThrows()
	{
		await using InMemoryChannelPair pair = new(maxBufferedBytes: 4);

		await WriteAsync(pair.ServerStream, "1234");
		await WriteAsync(pair.ServerStream, "5");

		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => ReadAsync(pair.Channel.Stream));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => WriteAsync(pair.ServerStream, "more"));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => WriteAsync(pair.Channel.Stream, "more"));
	}

	[Fact]
	public async Task DataThatWasRead_DoesNotCountTowardsTheLimit()
	{
		await using InMemoryChannelPair pair = new(maxBufferedBytes: 4);

		for (int i = 0; i < 3; i++)
		{
			await WriteAsync(pair.ServerStream, "1234");
			Assert.Equal("1234", await ReadAsync(pair.Channel.Stream));
		}
	}

	[Fact]
	public async Task WithLatency_DataArrivesWhenTheClockReachesIt()
	{
		ManualTimeProvider clock = new();
		await using InMemoryChannelPair pair = new(clock: clock, latency: TimeSpan.FromSeconds(2));

		await WriteAsync(pair.ServerStream, "slow");
		pair.CompleteServerWriting();
		Task<string> read = ReadToEndAsync(pair.Channel.Stream);
		clock.Advance(TimeSpan.FromSeconds(1));
		Assert.False(read.IsCompleted);
		await clock.AdvanceUntilCompletedAsync(read, TimeSpan.FromSeconds(1));

		Assert.Equal("slow", await read);
	}

	[Fact]
	public async Task APendingRead_ThatIsCancelled_Ends()
	{
		await using InMemoryChannelPair pair = new();
		using CancellationTokenSource source = new();

		Task<int> read = pair.Channel.Stream.ReadAsync(new byte[8], source.Token).AsTask();
		Assert.False(read.IsCompleted);
		await source.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(_bound, Token));
	}

	[Fact]
	public async Task LosingTheConnection_FailsPendingAndLaterCalls()
	{
		await using InMemoryChannelPair pair = new();
		Task<string> read = ReadAsync(pair.Channel.Stream);
		Task<DeviceChannelExit> exit = pair.Channel.WaitForExitAsync(Token).AsTask();

		pair.LoseConnection();

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => read.WaitAsync(_bound, Token));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => exit.WaitAsync(_bound, Token));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => WriteAsync(pair.Channel.Stream, "x"));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => ReadAsync(pair.ServerStream));
	}

	[Fact]
	public async Task DisposingTheChannelTwice_EndsTheServersRead_AndDoesNotThrow()
	{
		await using InMemoryChannelPair pair = new();
		await WriteAsync(pair.Channel.Stream, "bye");

		await pair.Channel.DisposeAsync();
		await pair.Channel.DisposeAsync();

		Assert.Equal("bye", await ReadToEndAsync(pair.ServerStream));
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => ReadAsync(pair.Channel.Stream));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => WriteAsync(pair.ServerStream, "x"));
		Assert.Equal(default, await pair.Channel.WaitForExitAsync(Token));
	}

	[Theory]
	[InlineData(7, null)]
	[InlineData(null, "TERM")]
	public async Task Exit_EndsTheStreams_AndReportsStatusOrSignal(int? status, string? signal)
	{
		await using InMemoryChannelPair pair = new();
		Task<DeviceChannelExit> wait = pair.Channel.WaitForExitAsync(Token).AsTask();
		Assert.False(wait.IsCompleted);
		await WriteAsync(pair.ServerErrorStream!, "oops");

		pair.Exit(status, signal);

		Assert.Equal(new DeviceChannelExit(status, signal), await wait.WaitAsync(_bound, Token));
		Assert.Equal(string.Empty, await ReadToEndAsync(pair.Channel.Stream));
		Assert.Equal("oops", await ReadToEndAsync(pair.Channel.ErrorStream!));
	}

	[Theory]
	[InlineData(DeviceChannelKind.Service)]
	[InlineData(DeviceChannelKind.Forward)]
	public async Task OnlyACommandChannel_HasAnErrorStream(DeviceChannelKind kind)
	{
		await using InMemoryChannelPair pair = new(kind);
		Task<DeviceChannelExit> wait = pair.Channel.WaitForExitAsync(Token).AsTask();

		pair.CompleteServerWriting();

		Assert.Equal(kind, pair.Channel.Kind);
		Assert.Null(pair.Channel.ErrorStream);
		Assert.Null(pair.ServerErrorStream);
		Assert.Equal(default, await wait.WaitAsync(_bound, Token));
	}

	[Fact]
	public async Task DropMessage_LeavesThatMessageOut()
	{
		await using InMemoryChannelPair pair = new(faults: ChannelFaultPlan.Empty.DropMessage(2));

		Assert.Equal("onethree", await ExchangeAsync(pair, "one", "two", "three"));
	}

	[Fact]
	public async Task Truncate_KeepsTheFirstBytesOfTheMessage()
	{
		await using InMemoryChannelPair pair = new(faults: ChannelFaultPlan.Empty.Truncate(1, 2));

		Assert.Equal("ontwo", await ExchangeAsync(pair, "one", "two"));
	}

	[Fact]
	public async Task CorruptFraming_WithoutADelimiter_InvertsTheFirstByte()
	{
		await using InMemoryChannelPair pair = new(faults: ChannelFaultPlan.Empty.CorruptFraming(1));
		await pair.ServerStream.WriteAsync(new byte[] { 0x00, 0x05 }, Token);
		pair.CompleteServerWriting();

		byte[] received = new byte[2];
		await pair.Channel.Stream.ReadExactlyAsync(received, Token);

		Assert.Equal([0xFF, 0x05], received);
	}

	[Fact]
	public async Task WithADelimiter_AMessageEndsAtTheDelimiter_WhateverTheWrites()
	{
		ChannelFaultPlan faults = ChannelFaultPlan.Delimited("]]>"u8).DropMessage(2);
		await using InMemoryChannelPair pair = new(faults: faults);

		Assert.Equal("a]]>c]]>", await ExchangeAsync(pair, "a]", "]>b]", "]>c]]>"));
	}

	[Fact]
	public async Task CorruptFraming_WithADelimiter_BreaksTheDelimiterOfThatMessage()
	{
		await using InMemoryChannelPair pair = new(faults: ChannelFaultPlan.Delimited(";"u8).CorruptFraming(1));
		await WriteAsync(pair.ServerStream, "a;b;");
		pair.CompleteServerWriting();

		using MemoryStream received = new();
		await pair.Channel.Stream.CopyToAsync(received, Token);

		Assert.Equal([(byte)'a', (byte)(';' ^ 0xFF), (byte)'b', (byte)';'], received.ToArray());
	}

	[Fact]
	public async Task CloseMidMessage_DeliversTheStart_ThenLosesTheConnection()
	{
		await using InMemoryChannelPair pair = new(faults: ChannelFaultPlan.Empty.CloseMidMessage(2, 1));
		await WriteAsync(pair.ServerStream, "one");
		await WriteAsync(pair.ServerStream, "two");

		Assert.Equal("one", await ReadAsync(pair.Channel.Stream));
		Assert.Equal("t", await ReadAsync(pair.Channel.Stream));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => ReadAsync(pair.Channel.Stream));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => WriteAsync(pair.Channel.Stream, "x"));
	}

	[Fact]
	public async Task DelayMessage_HoldsThatMessageAndTheOnesAfterIt()
	{
		ManualTimeProvider clock = new();
		await using InMemoryChannelPair pair = new(clock: clock, faults: ChannelFaultPlan.Empty.DelayMessage(2, TimeSpan.FromSeconds(5)));
		await WriteAsync(pair.ServerStream, "one");
		await WriteAsync(pair.ServerStream, "two");
		await WriteAsync(pair.ServerStream, "three");
		pair.CompleteServerWriting();

		Assert.Equal("one", await ReadAsync(pair.Channel.Stream));
		Task<string> rest = ReadToEndAsync(pair.Channel.Stream);
		clock.Advance(TimeSpan.FromSeconds(4));
		Assert.False(rest.IsCompleted);
		await clock.AdvanceUntilCompletedAsync(rest, TimeSpan.FromSeconds(1));

		Assert.Equal("twothree", await rest);
	}

	[Theory]
	[InlineData(DeviceChannelKind.Service)]
	[InlineData(DeviceChannelKind.Forward)]
	public async Task AChannelWithoutAnErrorStream_EndsInTheSameWays(DeviceChannelKind kind)
	{
		await using InMemoryChannelPair lost = new(kind);
		lost.LoseConnection();
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => ReadAsync(lost.Channel.Stream));

		await using InMemoryChannelPair full = new(kind, maxBufferedBytes: 1);
		await WriteAsync(full.ServerStream, "12");
		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => ReadAsync(full.Channel.Stream));

		await using InMemoryChannelPair disposed = new(kind);
		await disposed.Channel.DisposeAsync();
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => ReadAsync(disposed.Channel.Stream));
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => WriteAsync(disposed.Channel.Stream, "x"));
		_ = Assert.Throws<InvalidOperationException>(() => disposed.Exit(0));
	}

	[Fact]
	public async Task CloseMidMessage_OfAShorterMessage_LosesTheConnectionAfterIt()
	{
		await using InMemoryChannelPair pair = new(faults: ChannelFaultPlan.Empty.CloseMidMessage(1, 10));

		await WriteAsync(pair.ServerStream, "short");

		Assert.Equal("short", await ReadAsync(pair.Channel.Stream));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => ReadAsync(pair.Channel.Stream));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => WriteAsync(pair.ServerStream, "more"));
	}

	[Fact]
	[SuppressMessage("Performance", "CA1835:Prefer the 'Memory'-based overloads for 'ReadAsync' and 'WriteAsync'", Justification = "The array overloads are what this test runs.")]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous members are what this test runs.")]
	public async Task TheStreams_SupportWhatAChannelStreamDoes_AndNothingElse()
	{
		await using InMemoryChannelPair pair = new();
		Stream client = pair.Channel.Stream;
		Stream error = pair.Channel.ErrorStream!;

		Assert.True(client is { CanRead: true, CanWrite: true, CanSeek: false });
		Assert.True(error is { CanRead: true, CanWrite: false });
		Assert.True(pair.ServerErrorStream is { CanRead: false, CanWrite: true });
		_ = Assert.Throws<NotSupportedException>(() => client.Length);
		_ = Assert.Throws<NotSupportedException>(() => client.Position);
		_ = Assert.Throws<NotSupportedException>(() => client.Position = 0);
		_ = Assert.Throws<NotSupportedException>(() => client.Seek(0, SeekOrigin.Begin));
		_ = Assert.Throws<NotSupportedException>(() => client.SetLength(0));
		_ = await Assert.ThrowsAsync<NotSupportedException>(() => error.WriteAsync(new byte[1], Token).AsTask());
		_ = await Assert.ThrowsAsync<NotSupportedException>(() => ReadAsync(pair.ServerErrorStream!));
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.WriteAsync(new byte[1], new CancellationToken(canceled: true)).AsTask());
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pair.Channel.CompleteWritingAsync(new CancellationToken(canceled: true)).AsTask());

		client.Flush();
		await client.FlushAsync(Token);
		await client.WriteAsync(Array.Empty<byte>().AsMemory(), Token);
		await client.WriteAsync("ab"u8.ToArray(), 0, 2, Token);
		client.Write("c"u8.ToArray(), 0, 1);
		await pair.Channel.CompleteWritingAsync(Token);
		Assert.Equal("abc", await ReadToEndAsync(pair.ServerStream));

		await pair.ServerStream.WriteAsync("xy"u8.ToArray(), Token);
		byte[] buffer = new byte[2];
		Assert.Equal(1, client.Read(buffer, 0, 1));
		Assert.Equal(1, await client.ReadAsync(buffer, 1, 1, Token));
		Assert.Equal("xy"u8.ToArray(), buffer);

		await pair.ServerStream.DisposeAsync();
		Assert.Equal(string.Empty, await ReadToEndAsync(client));
		await client.DisposeAsync();
	}

	[Fact]
	public void TheFaults_RefuseValuesThatCannotMatch()
	{
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => ChannelFaultPlan.Empty.DropMessage(0));
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => ChannelFaultPlan.Empty.Truncate(1, -1));
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => ChannelFaultPlan.Empty.CloseMidMessage(1, -1));
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => ChannelFaultPlan.Empty.DelayMessage(1, TimeSpan.FromSeconds(-1)));
		_ = Assert.Throws<ArgumentException>(() => ChannelFaultPlan.Delimited(default));
	}

	private static Task WriteAsync(Stream stream, string text) => stream.WriteAsync(Encoding.UTF8.GetBytes(text), Token).AsTask();

	private static async Task<string> ReadAsync(Stream stream)
	{
		byte[] buffer = new byte[256];
		int read = await stream.ReadAsync(buffer, Token).AsTask().WaitAsync(_bound, Token);
		return Encoding.UTF8.GetString(buffer, 0, read);
	}

	private static async Task<string> ReadToEndAsync(Stream stream)
	{
		using StreamReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
		return await reader.ReadToEndAsync(Token).WaitAsync(_bound, Token);
	}

	private static async Task<string> ExchangeAsync(InMemoryChannelPair pair, params string[] writes)
	{
		foreach (string write in writes)
		{
			await WriteAsync(pair.ServerStream, write);
		}

		pair.CompleteServerWriting();
		return await ReadToEndAsync(pair.Channel.Stream);
	}
}
