// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net.Sockets;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The Telnet transport honours XOFF and XON from the device as flow control for what it writes: after XOFF the writes are held until XON, or until the safety limit passes. The device is a scripted
/// server on a loopback socket; no real device was available.
/// </summary>
public sealed class TelnetFlowControlTransportTests
{
	private const byte XON = 0x11;

	private const byte XOFF = 0x13;

	private const int FLOW_CONTROL_EVENT = 1206;

	private static readonly TimeSpan _holdLimit = TimeSpan.FromSeconds(TelnetTransport.FLOW_CONTROL_HOLD_LIMIT_SECONDS);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// The device sends XOFF followed by a marker text. The codec decodes in order, so once the marker can be read the XOFF has been seen.
	private static async Task SendXoffAsync(TelnetSession session)
	{
		await session.Server.WriteAsync((byte[])[XOFF, (byte)'o', (byte)'k'], Ct);
		Assert.Equal("ok", await TelnetHarness.ReadTextAsync(session.Transport, 2, Ct));
	}

	[Fact]
	public async Task Write_AfterXoff_IsHeld_AndNothingReachesTheDevice_UntilXon()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		await SendXoffAsync(session);

		Task write = session.Transport.WriteAsync("show version\r\n", Ct).AsTask();
		byte[] whileHeld = await LoopbackDevice.ReadWithinAsync(session.Server, TimeSpan.FromMilliseconds(400), Ct);
		bool completedWhileHeld = write.IsCompleted;
		await session.Server.WriteAsync((byte[])[XON], Ct);
		await write.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.False(completedWhileHeld);
		Assert.Empty(whileHeld);
		Assert.Equal("show version\r\n", Encoding.ASCII.GetString(await LoopbackDevice.ReadExactlyAsync(session.Server, 14, Ct)));
	}

	[Fact]
	public async Task Write_AfterXoffAndXon_IsNotHeld()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		await session.Server.WriteAsync((byte[])[XOFF, XON, (byte)'o', (byte)'k'], Ct);
		Assert.Equal("ok", await TelnetHarness.ReadTextAsync(session.Transport, 2, Ct));

		await session.Transport.WriteAsync("go\r\n", Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.Equal("go\r\n", Encoding.ASCII.GetString(await LoopbackDevice.ReadExactlyAsync(session.Server, 4, Ct)));
	}

	[Fact]
	public async Task Xoff_WithoutXon_ResumesTheWritesAfterTheSafetyLimit_AndLogsIt()
	{
		await using LoopbackDevice device = new();
		RecordingLogger logger = new();
		TelnetManualClock time = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, TelnetHarness.Request(device.Port, logger: logger, timeProvider: time), Ct);
		await SendXoffAsync(session);

		Task write = session.Transport.WriteAsync("show clock\r\n", Ct).AsTask();
		time.Advance(_holdLimit - TimeSpan.FromSeconds(1));
		await Task.Delay(200, Ct);
		bool completedBeforeTheLimit = write.IsCompleted;
		await time.AdvanceUntilCompletedAsync(write, TimeSpan.FromSeconds(1));
		await write.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// The device goes on sending text without an XON: that does not hold the writes again, only a new XOFF does.
		await session.Server.WriteAsync((byte[])[(byte)'m', (byte)'o', (byte)'r', (byte)'e'], Ct);
		Assert.Equal("more", await TelnetHarness.ReadTextAsync(session.Transport, 4, Ct));
		await session.Transport.WriteAsync("show users\r\n", Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.False(completedBeforeTheLimit);
		Assert.Equal("show clock\r\nshow users\r\n", Encoding.ASCII.GetString(await LoopbackDevice.ReadExactlyAsync(session.Server, 24, Ct)));
		(LogLevel Level, EventId Id, string Message) entry = Assert.Single(logger.Entries, static entry => entry.Id.Id == FLOW_CONTROL_EVENT);
		Assert.Equal(LogLevel.Debug, entry.Level);
		Assert.Equal($"The Telnet device 127.0.0.1:{device.Port} sent XOFF and no XON within {TelnetTransport.FLOW_CONTROL_HOLD_LIMIT_SECONDS} seconds; writes resume.", entry.Message);
	}

	[Fact]
	public async Task Write_CancelledWhileHeld_EndsAtOnce_SendsNothing_AndLeavesTheTransportUsable()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		await SendXoffAsync(session);
		using CancellationTokenSource cancel = new();

		Task write = session.Transport.WriteAsync("never sent\r\n", cancel.Token).AsTask();
		await Task.Delay(200, Ct);
		Stopwatch watch = Stopwatch.StartNew();
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await write);
		watch.Stop();
		await session.Server.WriteAsync((byte[])[XON], Ct);
		await session.Transport.WriteAsync("later\r\n", Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"The cancelled write took {watch.Elapsed}.");
		Assert.True(session.Transport.IsAlive);
		Assert.Equal("later\r\n", Encoding.ASCII.GetString(await LoopbackDevice.ReadExactlyAsync(session.Server, 7, Ct)));
	}

	[Fact]
	public async Task Dispose_WhileAWriteIsHeld_CompletesPromptly_AndTheWriteFailsAsAClosedConnection()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		await SendXoffAsync(session);
		Task write = session.Transport.WriteAsync("never sent\r\n", Ct).AsTask();
		await Task.Delay(200, Ct);
		Stopwatch watch = Stopwatch.StartNew();

		await session.Transport.DisposeAsync();
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await write.WaitAsync(TimeSpan.FromSeconds(10), Ct));
		watch.Stop();

		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"The dispose with a held write took {watch.Elapsed}.");
		Assert.Empty(await LoopbackDevice.ReadWithinAsync(session.Server, TimeSpan.FromSeconds(1), Ct));
	}

	[Fact]
	public async Task ReceiveLoop_KeepsReadingAndAnswering_WhileAWriteIsHeld()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		await SendXoffAsync(session);
		Task write = session.Transport.WriteAsync("held\r\n", Ct).AsTask();
		await Task.Delay(200, Ct);

		await session.Server.WriteAsync((byte[])[TelnetCodec.IAC, TelnetCodec.DO, 24, (byte)'m', (byte)'o', (byte)'r', (byte)'e'], Ct);
		string text = await TelnetHarness.ReadTextAsync(session.Transport, 4, Ct);
		byte[] refusal = await LoopbackDevice.ReadExactlyAsync(session.Server, 3, Ct);
		bool completedWhileHeld = write.IsCompleted;
		await session.Server.WriteAsync((byte[])[XON], Ct);
		await write.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.Equal("more", text);
		Assert.Equal((byte[])[TelnetCodec.IAC, TelnetCodec.WONT, 24], refusal);
		Assert.False(completedWhileHeld);
		Assert.Equal("held\r\n", Encoding.ASCII.GetString(await LoopbackDevice.ReadExactlyAsync(session.Server, 6, Ct)));
	}

	[Fact]
	public async Task Text_NeverContainsXonOrXoff()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);

		await session.Server.WriteAsync((byte[])[(byte)'R', XOFF, (byte)'1', XON, (byte)'#', XOFF, (byte)' ', XON], Ct);
		string text = await TelnetHarness.ReadTextAsync(session.Transport, 4, Ct);

		Assert.Equal("R1# ", text);
	}
}
