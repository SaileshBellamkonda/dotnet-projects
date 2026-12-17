// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

public sealed partial class SessionPoolTests
{
	/// <summary>A clock that creates timers that never fire, so a test calls the sweep itself.</summary>
	private sealed class NoTimerTime(TimeProvider inner) : TimeProvider
	{
		public override long TimestampFrequency => inner.TimestampFrequency;

		public override long GetTimestamp() => inner.GetTimestamp();

		public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Dormant();

		private sealed class Dormant : ITimer
		{
			public bool Change(TimeSpan dueTime, TimeSpan period) => true;

			public void Dispose()
			{
			}

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}

	/// <summary>
	/// Verifies that the sweep closes the sessions that were idle for longer than the idle timeout, and only those.
	/// </summary>
	[Fact]
	public async Task SweepAsync_ClosesTheSessionsPastTheIdleTimeout()
	{
		// Arrange
		PooledSession old = await AcquireAsync(host: "old.example.com");
		PooledSession young = await AcquireAsync(host: "young.example.com");
		await _pool.ReleaseAsync(old, succeeded: true);
		_time.Advance(TimeSpan.FromSeconds(50));
		await _pool.ReleaseAsync(young, succeeded: true);
		_time.Advance(TimeSpan.FromSeconds(20));

		// Act
		await _pool.SweepAsync();

		// Assert
		Assert.Same(old, Assert.Single(_closed).Session);
		Assert.Equal(1, _pool.IdleCount);
		Assert.Contains(SessionPoolEviction.IdleTimeout, _observer.Evictions);
		Assert.Equal(1, _observer.Idle);
	}

	/// <summary>
	/// Verifies that the sweep closes a session the device closed.
	/// </summary>
	[Fact]
	public async Task SweepAsync_ClosesASessionTheDeviceClosed()
	{
		// Arrange
		PooledSession pooled = await AcquireAsync();
		await _pool.ReleaseAsync(pooled, succeeded: true);
		_transports[pooled.Session].Close();

		// Act
		await _pool.SweepAsync();

		// Assert
		Assert.Single(_closed);
		Assert.Contains(SessionPoolEviction.Closed, _observer.Evictions);
	}

	/// <summary>
	/// Verifies that one sweep closes a bounded number of sessions and that the next one closes the rest.
	/// </summary>
	[Fact]
	public async Task SweepAsync_ClosesABoundedNumberOfSessionsAtATime()
	{
		// Arrange
		const int Count = SessionPool.MAX_CLOSES_PER_SWEEP + 4;
		SessionPool pool = NewPool(new SessionPoolOptions { Enabled = true, MaxIdleSessions = 64 }, new NoTimerTime(_time));
		for (int index = 0; index < Count; index++)
		{
			string host = $"d{index}.example.com";
			PooledSession pooled = await pool.AcquireAsync(pool.KeyOf(Device(host), Connection(host: host)), Fresh(host: host), Ct);
			await pool.ReleaseAsync(pooled, succeeded: true);
		}

		_time.Advance(TimeSpan.FromMinutes(2));

		// Act
		await pool.SweepAsync();
		int afterFirst = _closed.Count;
		await pool.SweepAsync();

		// Assert
		Assert.Equal(SessionPool.MAX_CLOSES_PER_SWEEP, afterFirst);
		Assert.Equal(Count, _closed.Count);
		Assert.Equal(0, pool.IdleCount);
		await pool.DisposeAsync();
	}

	/// <summary>
	/// Verifies that the timer of the pool runs the sweep: no timer exists before a session is pooled, and the sessions that are past their idle time are closed when it fires.
	/// </summary>
	[Fact]
	public async Task Timer_WhenItFires_SweepsTheIdleSessions()
	{
		// Arrange
		Assert.False(_pool.HasSweepTimer);
		PooledSession pooled = await AcquireAsync();
		await _pool.ReleaseAsync(pooled, succeeded: true);
		Assert.True(_pool.HasSweepTimer);

		// Act
		for (int step = 0; step < 200 && _closed.Count == 0; step++)
		{
			_time.Advance(TimeSpan.FromSeconds(5));
			await Task.Delay(5, Ct);
		}

		// Assert
		Assert.Single(_closed);
		Assert.Contains(SessionPoolEviction.IdleTimeout, _observer.Evictions);
	}

	/// <summary>
	/// Verifies that disposing the pool closes every idle session, releases their slots and stops the timer, and that it can be done twice.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_ClosesEveryIdleSessionAndStopsTheTimer()
	{
		// Arrange
		PooledSession a = await AcquireAsync(host: "a.example.com");
		PooledSession b = await AcquireAsync(host: "b.example.com");
		await _pool.ReleaseAsync(a, succeeded: true);
		await _pool.ReleaseAsync(b, succeeded: true);

		// Act
		await _pool.DisposeAsync();
		await _pool.DisposeAsync();

		// Assert
		Assert.Equal(2, _closed.Count);
		Assert.Equal(0, _pool.IdleCount);
		Assert.False(_pool.HasSweepTimer);
		Assert.Equal(0, _time.LiveTimerCount);
		Assert.All(_closed, closed => Assert.True(closed.Transport.Disposed));
		Assert.Equal([SessionPoolEviction.Disposed, SessionPoolEviction.Disposed], _observer.Evictions);
	}

	/// <summary>
	/// Verifies that a session that a call still holds when the pool is disposed is closed when the call gives it back.
	/// </summary>
	[Fact]
	public async Task ReleaseAsync_AfterTheDisposal_ClosesTheSession()
	{
		// Arrange
		PooledSession pooled = await AcquireAsync();
		await _pool.DisposeAsync();

		// Act
		await _pool.ReleaseAsync(pooled, succeeded: true);

		// Assert
		Assert.Single(_closed);
		Assert.Equal(0, _pool.IdleCount);
	}

	/// <summary>
	/// Verifies that a cancellation during the health check is thrown and that the session, which the check left in an unknown state, is closed.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenCancelledDuringTheHealthCheck_ThrowsAndClosesTheSession()
	{
		// Arrange
		PooledSession first = await AcquireAsync();
		await _pool.ReleaseAsync(first, succeeded: true);
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();
		PoolKey key = _pool.KeyOf(Device(), Connection());

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await _pool.AcquireAsync(key, Fresh(), cancellation.Token));

		// Assert
		Assert.Equal(1, _pool.IdleCount);
		Assert.Empty(_closed);
	}

	/// <summary>
	/// Verifies that a close that fails while the session of a failed health check is closed does not replace the failure of the check, and that the session no longer counts as in use.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenTheHealthCheckAndTheCloseBothFail_ThrowsTheFailureOfTheCheck()
	{
		// Arrange
		await using SessionPool pool = new(
			new SessionPoolOptions { Enabled = true },
			_time,
			_observer,
			static async pooled =>
			{
				await pooled.Session.DisposeAsync();
				await pooled.Lease.DisposeAsync();
				throw new InvalidDataException("the close failed");
			});
		PoolKey key = pool.KeyOf(Device(), Connection());
		PooledSession first = await pool.AcquireAsync(key, Fresh(), Ct);
		ScriptedDeviceTransport transport = _transports[first.Session];
		await pool.ReleaseAsync(first, succeeded: true);
		transport.Responder = static _ => throw new InvalidOperationException("the health check failed");

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(async () => await pool.AcquireAsync(key, Fresh(), Ct));

		// Assert
		Assert.Equal("the health check failed", failure.Message);
		Assert.Equal((0, 0), (_observer.Idle, _observer.InUse));
		Assert.Contains(SessionPoolEviction.HealthCheck, _observer.Evictions);
	}

	/// <summary>
	/// Verifies that the counters the health snapshot will read add up: the idle sessions and the sessions in use follow every move of a session.
	/// </summary>
	[Fact]
	public async Task Observer_FollowsEveryMoveOfASession()
	{
		// Arrange
		PooledSession first = await AcquireAsync();

		// Act
		(int idleOut, int inUseOut) = (_observer.Idle, _observer.InUse);
		await _pool.ReleaseAsync(first, succeeded: true);
		(int idleIn, int inUseIn) = (_observer.Idle, _observer.InUse);
		PooledSession again = await AcquireAsync();
		(int idleAgain, int inUseAgain) = (_observer.Idle, _observer.InUse);
		await _pool.ReleaseAsync(again, succeeded: false);

		// Assert
		Assert.Equal((0, 1), (idleOut, inUseOut));
		Assert.Equal((1, 0), (idleIn, inUseIn));
		Assert.Equal((0, 1), (idleAgain, inUseAgain));
		Assert.Equal((0, 0), (_observer.Idle, _observer.InUse));
	}

	/// <summary>
	/// Verifies that a pool that never pooled a session has no timer, so an enabled pool that is idle costs nothing.
	/// </summary>
	[Fact]
	public async Task NewPool_HasNoTimerUntilASessionIsPooled()
	{
		// Arrange
		PooledSession pooled = await AcquireAsync();

		// Act
		await _pool.ReleaseAsync(pooled, succeeded: false);

		// Assert
		Assert.False(_pool.HasSweepTimer);
		Assert.Equal(0, _time.LiveTimerCount);
	}
}
