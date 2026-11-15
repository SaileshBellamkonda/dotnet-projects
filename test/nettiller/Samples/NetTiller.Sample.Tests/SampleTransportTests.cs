// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Sample.SampleTestSupport;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// What the sample transport does beyond the clauses of the shared contract: the failures it reports with fixed text, what a cancelled write leaves behind, how it frees the writers when it is aborted, and how it lets go of the
/// device after every way a connection ends.
/// </summary>
public sealed class SampleTransportTests
{
	private const string SECRET_TEXT = "text-that-must-not-be-quoted";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// Fills the window of a device that stopped reading, so that the next write waits.
	private static async Task<(LoopbackDevice Device, IDeviceTransport Transport)> OpenStalledAsync()
	{
		LoopbackDevice device = new(prompt: null);
		IDeviceTransport transport = await OpenAsync(device);
		device.StopReading();
		for (int index = 0; index < LoopbackDevice.WINDOW_WRITES; index++)
		{
			await transport.WriteAsync("filler\n", Ct);
		}

		return (device, transport);
	}

	[Fact]
	public async Task Write_AfterTheDeviceClosed_FailsWithAFixedMessage_ThatDoesNotQuoteTheText()
	{
		LoopbackDevice device = new(prompt: null);
		await using IDeviceTransport transport = await OpenAsync(device);
		device.Close();
		Assert.True(await PollAsync(() => !transport.IsAlive));

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync(SECRET_TEXT, Ct));

		Assert.DoesNotContain(SECRET_TEXT, failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, device.Received.Length);
	}

	[Fact]
	public async Task Write_CancelledWhileItWaitsForTheDevice_ThrowsTheCancellation_AndLeavesTheTransportUsable()
	{
		(LoopbackDevice device, IDeviceTransport transport) = await OpenStalledAsync();
		await using IDeviceTransport owned = transport;
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task blocked = transport.WriteAsync("never delivered\n", cancel.Token).AsTask();

		_ = await Assert.ThrowsAsync<TimeoutException>(async () => await blocked.WaitAsync(TimeSpan.FromMilliseconds(300), Ct));
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await blocked);
		Assert.True(transport.IsAlive);
		Assert.Equal(1, device.OpenConnections);
	}

	[Fact]
	public async Task Abort_FreesTheWriterInsideTheWire_AndTheWritersThatWaitForTheGate()
	{
		(LoopbackDevice device, IDeviceTransport transport) = await OpenStalledAsync();
		await using IDeviceTransport owned = transport;
		Task inside = transport.WriteAsync("inside\n", Ct).AsTask();
		Task atTheGate = transport.WriteAsync("at the gate\n", Ct).AsTask();
		_ = await Assert.ThrowsAsync<TimeoutException>(async () => await Task.WhenAny(inside, atTheGate).WaitAsync(TimeSpan.FromMilliseconds(300), Ct));

		((IAbortableTransport)transport).Abort();

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await inside.WaitAsync(Arrival, Ct));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await atTheGate.WaitAsync(Arrival, Ct));
		Assert.False(transport.IsAlive);
		Assert.True(await PollAsync(() => device.OpenConnections == 0));
	}

	[Fact]
	public async Task Abort_LetsGoOfTheDevice_WithoutWaitingForTheDispose()
	{
		LoopbackDevice device = new(prompt: null);
		await using IDeviceTransport transport = await OpenAsync(device);

		((IAbortableTransport)transport).Abort();

		Assert.True(await PollAsync(() => device.OpenConnections == 0));
		Assert.False(transport.IsAlive);
	}

	[Fact]
	public async Task OutputBeyondTheLimit_EndsTheConnection_AndTheNextReadFailsWithTheLimitAndNoOutput()
	{
		LoopbackDevice device = new(prompt: null);
		await using IDeviceTransport transport = await OpenAsync(device, Request(maxBufferedOutputLength: 64));

		Assert.True(device.Send(new string('x', 200)));

		Assert.True(await PollAsync(() => !transport.IsAlive));
		DeviceOutputLimitExceededException failure = Assert.Throws<DeviceOutputLimitExceededException>(transport.ReadAvailable);
		Assert.Equal(64, failure.Limit);
		Assert.DoesNotContain("xxx", failure.Message, StringComparison.Ordinal);
		Assert.True(await PollAsync(() => device.OpenConnections == 0));
	}

	[Fact]
	public async Task Drop_LeavesTheOutputThatWasQueuedBeforeIt_ReadableBeforeTheTransportEnds()
	{
		LoopbackDevice device = new(prompt: null);
		await using IDeviceTransport transport = await OpenAsync(device);

		Assert.True(device.Send("last words\r\n"));
		device.Drop();
		string text = await ReadUntilAsync(transport, static text => text.Length >= "last words\r\n".Length);

		Assert.Equal("last words\r\n", text);
		Assert.True(await PollAsync(() => !transport.IsAlive));
		Assert.True(await PollAsync(() => device.OpenConnections == 0));
	}

	[Fact]
	public async Task DisposeAsync_AfterTheDeviceEndedTheConnection_LetsGoOfTheDeviceOnce()
	{
		LoopbackDevice device = new(prompt: null);
		IDeviceTransport transport = await OpenAsync(device);
		device.Close();
		Assert.True(await PollAsync(() => device.OpenConnections == 0));

		await transport.DisposeAsync();
		await transport.DisposeAsync();

		Assert.Equal(0, device.OpenConnections);
		Assert.Equal(1, device.Connections);
	}

	[Fact]
	public async Task Write_OfALargeText_ReachesTheDeviceComplete_AndAnEmptyWriteSendsNothing()
	{
		LoopbackDevice device = new(prompt: null);
		await using IDeviceTransport transport = await OpenAsync(device);
		string large = new('l', 300_000);

		await transport.WriteAsync(string.Empty, Ct);
		await transport.WriteAsync(large, Ct);

		Assert.True(await PollAsync(() => device.Received.Length >= large.Length));
		Assert.Equal(large, device.Received);
	}
}
