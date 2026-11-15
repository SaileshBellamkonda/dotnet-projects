// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The Telnet transport over a real loopback socket that plays the device.
/// </summary>
public sealed class TelnetTransportTests
{
	private const byte IAC = TelnetCodec.IAC;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Connect_ToAListeningPort_IsAliveAtOnce()
	{
		await using LoopbackDevice device = new();

		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;

		Assert.True(transport.IsAlive);
	}

	[Fact]
	public async Task Connect_ToAClosedPort_IsAConnectionFailure_NamingTheSocketError()
	{
		int port;
		await using (LoopbackDevice probe = new())
		{
			port = probe.Port;
		}

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(
			async () => await TelnetHarness.AllowedFactory().CreateAsync(TelnetHarness.Request(port), Ct));

		Assert.Contains(nameof(SocketError.ConnectionRefused), failure.Message, StringComparison.Ordinal);
		Assert.Contains($"127.0.0.1:{port}", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Text_WithoutProtocolBytes_IsReadExactlyAsSent()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		await server.WriteAsync(Encoding.UTF8.GetBytes("Router> café\r\n"), Ct);

		Assert.Equal("Router> café\r\n", await TelnetHarness.ReadTextAsync(transport, 14, Ct));
	}

	[Fact]
	public async Task MultiByteCharacter_SplitOverTwoSends_IsReassembled()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;
		byte[] euro = Encoding.UTF8.GetBytes("€");

		await server.WriteAsync(euro.AsMemory(0, 1), Ct);
		await server.FlushAsync(Ct);
		await Task.Delay(100, Ct);
		await server.WriteAsync(euro.AsMemory(1), Ct);

		Assert.Equal("€", await TelnetHarness.ReadTextAsync(transport, 1, Ct));
	}

	[Fact]
	public async Task Write_ArrivesByteForByte()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		await transport.WriteAsync("show version\r\n", Ct);

		Assert.Equal("show version\r\n", Encoding.UTF8.GetString(await LoopbackDevice.ReadExactlyAsync(server, 14, Ct)));
	}

	[Fact]
	public async Task Write_OfALiteralIacByte_ArrivesDoubled()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, TelnetHarness.Request(device.Port, encoding: Encoding.Latin1), Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		await transport.WriteAsync("aÿb", Ct);

		Assert.Equal((byte[])[(byte)'a', IAC, IAC, (byte)'b'], await LoopbackDevice.ReadExactlyAsync(server, 4, Ct));
	}

	[Fact]
	public async Task DoubledIacFromTheDevice_IsOneLiteralByte()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, TelnetHarness.Request(device.Port, encoding: Encoding.Latin1), Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		await server.WriteAsync((byte[])[(byte)'a', IAC, IAC, (byte)'b'], Ct);

		Assert.Equal("aÿb", await TelnetHarness.ReadTextAsync(transport, 3, Ct));
	}

	[Theory]
	[InlineData(TelnetCodec.DO, TelnetCodec.WONT)]
	[InlineData(TelnetCodec.WILL, TelnetCodec.DONT)]
	public async Task OptionRequest_IsRefusedOnTheWire(byte request, byte expectedReply)
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		await server.WriteAsync((byte[])[IAC, request, 24], Ct);

		Assert.Equal((byte[])[IAC, expectedReply, 24], await LoopbackDevice.ReadExactlyAsync(server, 3, Ct));
	}

	[Fact]
	public async Task RepeatedRequest_IsRefusedOnce()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		await server.WriteAsync((byte[])[IAC, TelnetCodec.DO, 1, IAC, TelnetCodec.DO, 1, IAC, TelnetCodec.DO, 1], Ct);
		byte[] first = await LoopbackDevice.ReadExactlyAsync(server, 3, Ct);
		byte[] more = await LoopbackDevice.ReadWithinAsync(server, TimeSpan.FromMilliseconds(400), Ct);

		Assert.Equal((byte[])[IAC, TelnetCodec.WONT, 1], first);
		Assert.Empty(more);
	}

	[Fact]
	public async Task DontAndWont_GetNoReply()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		await server.WriteAsync((byte[])[IAC, TelnetCodec.DONT, 1, IAC, TelnetCodec.WONT, 3, (byte)'x'], Ct);

		Assert.Equal("x", await TelnetHarness.ReadTextAsync(transport, 1, Ct));
		Assert.Empty(await LoopbackDevice.ReadWithinAsync(server, TimeSpan.FromMilliseconds(300), Ct));
	}

	[Fact]
	public async Task NegotiationInterleavedWithText_YieldsOnlyText_AndOrderedReplies()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		await server.WriteAsync((byte[])[(byte)'A', IAC, TelnetCodec.DO, 1, (byte)'B', IAC, TelnetCodec.WILL, 3, (byte)'C'], Ct);

		Assert.Equal("ABC", await TelnetHarness.ReadTextAsync(transport, 3, Ct));
		Assert.Equal((byte[])[IAC, TelnetCodec.WONT, 1, IAC, TelnetCodec.DONT, 3], await LoopbackDevice.ReadExactlyAsync(server, 6, Ct));
	}

	[Fact]
	public async Task WritesAndRefusals_NeverInterleaveOnTheWire()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;
		string command = new string('c', 2000) + "\r\n";
		Task negotiation = Task.Run(
			async () =>
			{
				for (byte option = 0; option < 40; option++)
				{
					await server.WriteAsync((byte[])[IAC, TelnetCodec.DO, option], Ct);
				}
			},
			Ct);

		await transport.WriteAsync(command, Ct);
		await negotiation;
		byte[] received = await LoopbackDevice.ReadExactlyAsync(server, command.Length + (40 * 3), Ct);

		// The command is one contiguous run: every refusal sits before it or after it, never inside it.
		int start = Array.IndexOf(received, (byte)'c');
		Assert.True(start >= 0);
		Assert.Equal(command, Encoding.ASCII.GetString(received, start, command.Length));
		Assert.Equal(40, (received.Length - command.Length) / 3);
	}

	[Fact]
	public async Task OrderlyClose_EndsTheTransport_AfterTheTextBeforeIt()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		await server.WriteAsync(Encoding.ASCII.GetBytes("bye\r\n"), Ct);
		server.Socket.Shutdown(SocketShutdown.Both);
		await server.DisposeAsync();

		Assert.Equal("bye\r\n", await TelnetHarness.ReadTextAsync(transport, 5, Ct));
		Assert.True(await TelnetHarness.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), Ct));
		Assert.False(await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct));
	}

	[Fact]
	public async Task Reset_EndsTheTransport()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;

		device.Reset();

		Assert.True(await TelnetHarness.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), Ct));
		Assert.False(await transport.WaitForDataAsync(TimeSpan.FromSeconds(5), Ct));
	}

	[Fact]
	public async Task Write_AfterTheDeviceClosed_IsAConnectionFailure()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;
		await server.DisposeAsync();
		Assert.True(await TelnetHarness.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), Ct));

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync("late\r\n", Ct));
	}

	[Fact]
	public async Task Dispose_ClosesTheSocketAtOnce_AndIsIdempotent()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;
		Stopwatch watch = Stopwatch.StartNew();

		await transport.DisposeAsync();
		await transport.DisposeAsync();
		watch.Stop();

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"The dispose took {watch.Elapsed.TotalMilliseconds:0} ms.");
		Assert.False(transport.IsAlive);
		Assert.True(await LoopbackDevice.ReadsToTheEndAsync(server, TimeSpan.FromSeconds(5), Ct));
		Assert.True(((TelnetTransport)transport).ReceiveLoop.IsCompleted);
	}

	[Fact]
	public async Task Abort_FromManyThreads_IsIdempotent_AndFreesAPendingWait()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;
		Task<bool> pending = transport.WaitForDataAsync(TimeSpan.FromMinutes(5), Ct).AsTask();

		Parallel.For(0, 16, _ => ((IAbortableTransport)transport).Abort());

		Assert.False(transport.IsAlive);
		Assert.False(await pending.WaitAsync(TimeSpan.FromSeconds(5), Ct));
		Assert.True(await LoopbackDevice.ReadsToTheEndAsync(server, TimeSpan.FromSeconds(5), Ct));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync("late\r\n", Ct));
	}

	[Fact]
	public async Task CancelledWait_ReturnsWithinOneSecond()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		using CancellationTokenSource cancel = new();
		cancel.CancelAfter(TimeSpan.FromMilliseconds(150));

		Stopwatch watch = Stopwatch.StartNew();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await transport.WaitForDataAsync(TimeSpan.FromMinutes(5), cancel.Token));
		watch.Stop();

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1), $"The cancelled wait took {watch.Elapsed.TotalMilliseconds:0} ms.");
		Assert.True(transport.IsAlive);
	}

	[Fact]
	public async Task WaitForData_WithNothingSent_TimesOutWithFalse_WhileOpen()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;

		Assert.False(await transport.WaitForDataAsync(TimeSpan.FromMilliseconds(200), Ct));
		Assert.True(transport.IsAlive);
		Assert.Equal(string.Empty, transport.ReadAvailable());
	}

	[Fact]
	public async Task Flood_NobodyReads_ClosesTheConnection_AndReportsTheLimit()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, TelnetHarness.Request(device.Port, maxBufferedOutputLength: 8192), Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;
		byte[] block = [.. Enumerable.Repeat((byte)'y', 4096)];

		try
		{
			for (int i = 0; i < 64; i++)
			{
				await server.WriteAsync(block, Ct);
			}
		}
		catch (IOException)
		{
			// The transport closed the connection while the device was still sending: that is what is being proved.
		}

		Assert.True(await TelnetHarness.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), Ct));
		DeviceOutputLimitExceededException failure = Assert.Throws<DeviceOutputLimitExceededException>(transport.ReadAvailable);
		Assert.Equal(8192, failure.Limit);
		Assert.True(await LoopbackDevice.ReadsToTheEndAsync(server, TimeSpan.FromSeconds(5), Ct));
	}

	[Fact]
	public async Task EndlessSubnegotiation_ClosesTheConnection_AfterTheTextBeforeIt()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		byte[] endless = [(byte)'o', (byte)'k', IAC, TelnetCodec.SB, .. new byte[TelnetCodec.MAX_SUBNEGOTIATION_BYTES + 10]];
		await server.WriteAsync(endless, Ct);

		Assert.True(await TelnetHarness.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), Ct));
		Assert.Equal("ok", transport.ReadAvailable());
		Assert.True(await LoopbackDevice.ReadsToTheEndAsync(server, TimeSpan.FromSeconds(5), Ct));
	}

	[Fact]
	public async Task OptionFlood_ClosesTheConnection_AtTheReplyBudget()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;
		List<byte> flood = [];
		for (int i = 0; i < TelnetCodec.MAX_NEGOTIATION_REPLIES + 50; i++)
		{
			flood.AddRange([IAC, TelnetCodec.DO, 1, IAC, TelnetCodec.DONT, 1]);
		}

		try
		{
			await server.WriteAsync(flood.ToArray(), Ct);
		}
		catch (IOException)
		{
			// The transport may close before the device finished sending.
		}

		Assert.True(await TelnetHarness.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), Ct));
		Assert.True(await LoopbackDevice.ReadsToTheEndAsync(server, TimeSpan.FromSeconds(5), Ct));
	}

	[Fact]
	public async Task Write_BeyondTheCap_IsRefused_AndNothingIsSent()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;

		_ = await Assert.ThrowsAsync<ArgumentException>(async () => await transport.WriteAsync(new string('x', TelnetTransport.MAX_WRITE_BYTES + 1), Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await transport.WriteAsync(null!, Ct));

		Assert.Empty(await LoopbackDevice.ReadWithinAsync(server, TimeSpan.FromMilliseconds(300), Ct));
		Assert.True(transport.IsAlive);
	}

	[Fact]
	public async Task CancelledWrite_ThatIsBlocked_ClosesTheConnection()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		IDeviceTransport transport = session.Transport;
		NetworkStream server = session.Server;
		string block = new('x', TelnetTransport.MAX_WRITE_BYTES);
		using CancellationTokenSource cancel = new();

		// The device never reads, so the socket buffers fill and a write blocks; cancelling it must not leave a half-written command on a connection that stays usable.
		Task? blocked = null;
		for (int i = 0; i < 200 && blocked is null; i++)
		{
			Task write = transport.WriteAsync(block, cancel.Token).AsTask();
			Task first = await Task.WhenAny(write, Task.Delay(TimeSpan.FromMilliseconds(300), Ct));
			if (first != write)
			{
				blocked = write;
			}
		}

		Assert.NotNull(blocked);
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await blocked!);
		Assert.True(await TelnetHarness.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), Ct));
		Assert.True(await LoopbackDevice.ReadsToTheEndAsync(server, TimeSpan.FromSeconds(30), Ct));
	}

	[Fact]
	public async Task Connection_IsWarnedAbout_OncePerAttempt_WithoutAnySecret()
	{
		await using LoopbackDevice device = new();
		RecordingLogger logger = new();
		DeviceTransportRequest request = new()
		{
			Host = "127.0.0.1",
			Port = device.Port,
			DeviceType = "cisco_ios",
			Username = "ops-user",
			Password = "hunter2-secret",
			Logger = logger,
		};

		for (int attempt = 0; attempt < 2; attempt++)
		{
			await using IDeviceTransport transport = await TelnetHarness.AllowedFactory().CreateAsync(request, Ct);
			_ = await device.AcceptAsync(Ct);
		}

		Assert.Equal(2, logger.Entries.Count(static entry => entry.Id.Id == 1200 && entry.Level == LogLevel.Warning));
		Assert.All(logger.Entries, static entry =>
		{
			Assert.DoesNotContain("hunter2", entry.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("ops-user", entry.Message, StringComparison.Ordinal);
		});
		Assert.Contains(logger.Entries, entry => entry.Message.Contains($"127.0.0.1:{device.Port}", StringComparison.Ordinal));
	}
}
