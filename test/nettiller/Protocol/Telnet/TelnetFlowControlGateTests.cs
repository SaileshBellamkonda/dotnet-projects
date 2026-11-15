// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// A write that waits for the write gate while the device sends XOFF: it must not send when it gets the gate, but give it back and wait for the XON. The gate is held by a write that is stuck because the
/// device does not read.
/// </summary>
public sealed class TelnetFlowControlGateTests
{
	private const byte XON = 0x11;

	private const byte XOFF = 0x13;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Write_WaitingForTheGate_WhenXoffArrives_GivesTheGateBack_AndWaitsForXon()
	{
		await using LoopbackDevice device = new();
		await using TelnetSession session = await TelnetHarness.ConnectAsync(device, null, Ct);
		string chunk = new('a', TelnetTransport.MAX_WRITE_BYTES);

		// The device does not read, so writes go on until one is stuck on the socket; that write holds the gate.
		int chunks = 0;
		Task stuck = Task.CompletedTask;
		while (stuck.IsCompleted && chunks < 64)
		{
			stuck = session.Transport.WriteAsync(chunk, Ct).AsTask();
			chunks++;
			try
			{
				await stuck.WaitAsync(TimeSpan.FromMilliseconds(400), Ct);
			}
			catch (TimeoutException)
			{
			}
		}

		Assert.False(stuck.IsCompleted, "No write was stuck, so the gate could not be held.");

		// The next write finds the gate taken and waits for it; the device then asks for the output to stop.
		Task waiting = session.Transport.WriteAsync("after\r\n", Ct).AsTask();
		await session.Server.WriteAsync((byte[])[XOFF, (byte)'o', (byte)'k'], Ct);
		Assert.Equal("ok", await TelnetHarness.ReadTextAsync(session.Transport, 2, Ct));

		// The device reads what it was sent, the stuck write ends and the gate is free: the waiting write gets it, finds the output held, and sends nothing.
		byte[] received = await LoopbackDevice.ReadExactlyAsync(session.Server, chunks * TelnetTransport.MAX_WRITE_BYTES, Ct);
		await stuck.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		byte[] whileHeld = await LoopbackDevice.ReadWithinAsync(session.Server, TimeSpan.FromMilliseconds(400), Ct);
		bool completedWhileHeld = waiting.IsCompleted;
		await session.Server.WriteAsync((byte[])[XON], Ct);
		await waiting.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.Equal(chunks * TelnetTransport.MAX_WRITE_BYTES, received.Length);
		Assert.Empty(whileHeld);
		Assert.False(completedWhileHeld);
		Assert.Equal("after\r\n", Encoding.ASCII.GetString(await LoopbackDevice.ReadExactlyAsync(session.Server, 7, Ct)));
	}
}
