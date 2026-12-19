// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

public sealed partial class SessionPoolTests
{
	// A session slot like the one a coordinator over a store gives, which can be reported lost.
	private Func<CancellationToken, Task<(DeviceLease Lease, DeviceSession Session)>> Losable(CancellationTokenSource lost, Action<ScriptedDeviceTransport>? configure = null)
	{
		Func<CancellationToken, Task<(DeviceLease Lease, DeviceSession Session)>> open = Fresh(configure: configure);
		return async token =>
		{
			(DeviceLease held, DeviceSession session) = await open(token);
			return (new DeviceLease(held.Key, held.Slots, held.FenceToken, held.DisposeAsync, lost.Token), session);
		};
	}

	private async Task<PooledSession> AcquireLosableAsync(CancellationTokenSource lost, Action<ScriptedDeviceTransport>? configure = null) =>
		await _pool.AcquireAsync(_pool.KeyOf(Device(), Connection()), Losable(lost, configure), Ct);

	/// <summary>Verifies that an idle session whose lease is lost is closed at once, and that the disposal of the pool waits for that close.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task LostLease_OfAnIdleSession_ClosesItAtOnce()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		PooledSession pooled = await AcquireLosableAsync(lost);
		await _pool.ReleaseAsync(pooled, succeeded: true);

		// Act
		await lost.CancelAsync();
		int idle = _pool.IdleCount;
		await _pool.DisposeAsync();

		// Assert
		Assert.Equal(0, idle);
		Assert.Equal([SessionPoolEviction.LeaseLost], _observer.Evictions);
		Assert.Same(pooled, Assert.Single(_closed).Session);
	}

	/// <summary>
	/// Verifies that the loss of a lease does not touch the session while a call holds it, and that the session is closed when the call gives it back, also when the call ended well.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task LostLease_OfASessionThatACallHolds_ClosesItWhenItComesBack()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		await _pool.ReleaseAsync(await AcquireLosableAsync(lost), succeeded: true);
		PooledSession held = await AcquireLosableAsync(lost);

		// Act
		await lost.CancelAsync();
		bool aliveWhileHeld = held.Session.IsAlive;
		int closedWhileHeld = _closed.Count;
		await _pool.ReleaseAsync(held, succeeded: true);

		// Assert
		Assert.True(aliveWhileHeld);
		Assert.Equal(0, closedWhileHeld);
		Assert.Equal(0, _pool.IdleCount);
		Assert.Equal(1, _observer.Discards);
		Assert.Same(held, Assert.Single(_closed).Session);
	}

	/// <summary>Verifies that a session whose lease is lost during the health check of a reuse is closed and not handed out.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task LostLease_DuringTheHealthCheck_ClosesTheSessionAndOpensAnother()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		using CancellationTokenSource kept = new();
		bool armed = false;
		PooledSession first = await AcquireLosableAsync(lost, transport =>
		{
			Func<string, IReadOnlyList<ScriptChunk>?> device = transport.Responder!;
			transport.Responder = data =>
			{
				if (armed)
				{
					lost.Cancel();
				}

				return device(data);
			};
		});
		await _pool.ReleaseAsync(first, succeeded: true);
		armed = true;

		// Act
		PooledSession second = await AcquireLosableAsync(kept);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal([SessionPoolEviction.LeaseLost], _observer.Evictions);
		Assert.Equal(0, _observer.Hits);
		await _pool.ReleaseAsync(second, succeeded: false);
	}

	/// <summary>Verifies that a sweep that runs before the pool was told of a lost lease closes the session for that reason.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SweepAsync_WithALostLeaseThatIsNotReportedYet_ClosesTheSession()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		PooledSession pooled = await AcquireLosableAsync(lost);
		await _pool.ReleaseAsync(pooled, succeeded: true);
		Task sweep = Task.CompletedTask;

		// Registered after the pool, so it runs before the callback of the pool.
		await using CancellationTokenRegistration first = lost.Token.Register(() => sweep = _pool.SweepAsync());

		// Act
		await lost.CancelAsync();
		await sweep;

		// Assert
		Assert.Equal([SessionPoolEviction.LeaseLost], _observer.Evictions);
		Assert.Same(pooled, Assert.Single(_closed).Session);
	}

	/// <summary>Verifies that a close of a session with a lost lease that fails is reported, and does not fail the disposal of the pool.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task LostLease_WhenTheCloseFails_ReportsItAndTheDisposalEndsWell()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		SessionPool pool = new(new SessionPoolOptions { Enabled = true }, _time, _observer, static async pooled =>
		{
			await pooled.Session.DisposeAsync();
			await pooled.Lease.DisposeAsync();
			throw new InvalidOperationException("close failed");
		});
		PooledSession pooled = await pool.AcquireAsync(pool.KeyOf(Device(), Connection()), Losable(lost), Ct);
		await pool.ReleaseAsync(pooled, succeeded: true);

		// Act
		await lost.CancelAsync();
		await pool.DisposeAsync();

		// Assert
		_ = Assert.IsType<InvalidOperationException>(Assert.Single(_observer.SweepFailures));
	}
}
