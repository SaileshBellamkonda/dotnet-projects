// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Consumer;

namespace GoldBull.NetTiller.Testing.Chaos;

/// <content>The scenarios in which a pooled session meets a device that changed while the session was idle, a call that fails, and a call that comes back while another one waits.</content>
public sealed partial class ChaosScenarioTests
{
	/// <summary>
	/// Provokes a device that closes the connection of a session while that session sits idle in the pool (a restart of the device). Section 17.1 (connection pooling is off by default) says that a session goes back to the pool only when its channel is alive; what the next call does
	/// with a session whose channel the device closed afterwards is the behaviour of the pool and not a sentence of the documentation: the call finds the session stale, closes it without asking the dead channel anything (an eviction, not a failed health check), connects anew
	/// and succeeds.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task PooledSession_WhoseDeviceClosedTheChannelWhileIdle_IsEvictedAndTheNextCallConnectsAnew()
	{
		// Arrange
		(ServiceProvider provider, _) = Host(configure: static options => options.SessionPoolEnabled = true);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		_ = await client.SendCommandAsync(ChaosHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken);
		NetTillerPoolCounts pooled = Pool(provider);
		TimeSpan start = _clock.Elapsed;

		// Act
		device.Reload();
		CommandResult second = await client.SendCommandAsync(ChaosHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken);
		NetTillerPoolCounts after = Pool(provider);

		// Assert
		Assert.Equal((1L, 0L, 1L), (pooled.Idle, pooled.Hits, pooled.Misses));
		Assert.False(second.Failed);
		Assert.Equal(string.Empty, second.Output);
		Assert.Equal(2, device.Ports.Count);
		Assert.Equal((1L, 0L, 2L, 1L, 0L), (after.Idle, after.Hits, after.Misses, after.Evictions, after.HealthCheckFailures));
		Assert.Equal(_openCost, _clock.Elapsed - start);
	}

	/// <summary>
	/// Provokes a device that answers the health check of a pooled session at the edge of the second it is allowed. Documented (section 17.1, connection pooling is off by default): "every reuse starts with a health check, Enter and a prompt within one second". The device answers
	/// the Enter of the check one tick before the second, or one tick after it, on the manual clock. The answer in time keeps the session: the call reuses it (a hit) and the clock moves by the answer time and no more. The answer too late fails the check after exactly one second (the
	/// session is closed as one that failed its check, not as one the device closed), and the call connects anew, which costs the one second and an open.
	/// </summary>
	/// <param name="answersAfterTicks">When the device answers the Enter of the health check, in ticks after it was written.</param>
	/// <param name="hits">How many pooled sessions the pool handed out for the second call.</param>
	/// <param name="healthCheckFailures">How many health checks failed.</param>
	/// <param name="ports">How many connections were opened in all.</param>
	/// <param name="elapsedTicks">How long the second call took on the manual clock, in ticks.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(9_999_999L, 1L, 0L, 1, 9_999_999L)]
	[InlineData(10_000_001L, 0L, 1L, 2, 14_000_000L)]
	public async Task PooledSession_WhoseDeviceAnswersTheHealthCheckAtTheEdgeOfTheSecond_IsKeptWhenInTime_AndReplacedWhenLate(long answersAfterTicks, long hits, long healthCheckFailures, int ports, long elapsedTicks)
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host(configure: static options => options.SessionPoolEnabled = true);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		_ = await client.SendCommandAsync(ChaosHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken);
		gates.Transports[0].DelayNextAnswer(TimeSpan.FromTicks(answersAfterTicks));
		TimeSpan start = _clock.Elapsed;

		// Act
		CommandResult second = await client.SendCommandAsync(ChaosHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken);
		NetTillerPoolCounts after = Pool(provider);

		// Assert
		Assert.False(second.Failed);
		Assert.Equal(string.Empty, second.Output);
		Assert.Equal(ports, device.Ports.Count);
		Assert.Equal((1L, hits, 1L + healthCheckFailures, healthCheckFailures, healthCheckFailures), (after.Idle, after.Hits, after.Misses, after.Evictions, after.HealthCheckFailures));
		Assert.Equal(TimeSpan.FromTicks(elapsedTicks), _clock.Elapsed - start);
	}

	/// <summary>
	/// Provokes a call that finishes while another call waits for the slot it holds. Documented (section 4.7): a session is not pooled behind a call that waits for the slot it holds; the call that comes back closes it and the waiting call connects anew. The first call is held in
	/// the middle of its command, the second call queues for the only slot, and the first is released: the session goes away (a discard, no hit), the second call is served by a new connection, and the slot is held once. The interleaving in which a session comes back between the two
	/// looks of a call that begins to wait cannot be built from outside: there is no suspension between them (<c>SessionPool.AcquireAsync</c>, the first <c>TryReuseAsync</c> returns without awaiting and the waiter is registered at once), so only a second thread could slip in, and the
	/// pool offers no hook there; the late look is judged by reading.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task PooledSession_ReturningWhileACallWaitsForItsSlot_IsClosedAndNotPooledBehindTheWaiter()
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host(configure: static options => options.SessionPoolEnabled = true);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		gates.Arm("show version");
		Task<CommandResult> first = client.SendCommandAsync(ChaosHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken);
		await EnteredAsync(gates);

		// Act
		Task<CommandResult> second = client.SendCommandAsync(ChaosHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken);
		await UntilAsync(() => Leases(provider).Waiters == 1, "The second call never began to wait for the slot.");
		gates.Release();
		await UntilAsync(() => first.IsCompleted && second.IsCompleted, "A call stayed behind: the returning session was pooled behind the call that waits for its slot.");
		_ = await first;
		_ = await second;
		NetTillerPoolCounts after = Pool(provider);

		// Assert
		Assert.Equal(2, device.Ports.Count);
		Assert.Equal((1L, 0L, 2L, 1L), (after.Idle, after.Hits, after.Misses, after.Discards));
		Assert.Equal(1L, Leases(provider).HeldSlots);
	}

	/// <summary>
	/// Provokes a call that is cancelled in the middle of its command while the pool is on. Documented (section 17.1, a session knows whether it can vouch for its shell, and connection pooling is off by default): a session that an operation poisoned is never pooled. The call
	/// ends in the cancellation, the session is not kept (nothing idle, nothing in use, the slot released), and the next call connects anew and succeeds, its session then being the one that is pooled.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task PooledSession_OfACallThatWasCancelled_IsNotPooled_AndTheNextCallConnectsAnew()
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(30)), static options => options.SessionPoolEnabled = true);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		using CancellationTokenSource timer = new(TimeSpan.FromMilliseconds(2500), _clock);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken, timer.Token);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => client.SendCommandAsync(ChaosHost.Target(), "show version", cancellationToken: cancel.Token));
		NetTillerPoolCounts afterTheCancellation = Pool(provider);
		long slotsAfterTheCancellation = Leases(provider).HeldSlots;
		CommandResult next = await client.SendCommandAsync(ChaosHost.Target(), "show clock", cancellationToken: TestContext.Current.CancellationToken);
		NetTillerPoolCounts after = Pool(provider);

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(failure);
		Assert.Equal(1, gates.Transports[0].Aborts);
		Assert.Equal((0L, 0L, 0L), (afterTheCancellation.Idle, afterTheCancellation.InUse, slotsAfterTheCancellation));
		Assert.False(next.Failed);
		Assert.Equal(2, device.Ports.Count);
		Assert.Equal((1L, 0L, 2L), (after.Idle, after.Hits, after.Misses));
	}
}
