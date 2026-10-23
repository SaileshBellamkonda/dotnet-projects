// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="SessionPool"/> where calls overlap: a session that is pooled while a call closes the stale ones, a cancellation during the health check of a reuse, calls that connect at the same time for one device,
/// and a timer tick that comes while a sweep still closes sessions.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionPoolInterleavingTests
{
	private const string HOST = "device.example.com";

	private const string OTHER_HOST = "other.example.com";

	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _idleTimeout = TimeSpan.FromMinutes(1);

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a session that comes back into the pool while a call is closing the stale sessions of its key is found by that call, which uses it instead of connecting anew: the call looked once before it registered as waiting
	/// and finds nothing but the stale session, then looks again and finds the session that was pooled in between.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenASessionIsPooledWhileTheStaleOnesAreClosed_ReusesItWithoutConnecting()
	{
		// Arrange
		await using SessionPoolRig rig = new();
		PooledSession stale = await rig.AcquireAsync(HOST, capacity: 2, TimeSpan.Zero, Ct);
		PooledSession spare = await rig.AcquireAsync(HOST, capacity: 2, TimeSpan.Zero, Ct);
		await rig.Pool.ReleaseAsync(stale, succeeded: true);
		rig.Transports[stale.Session].Close();
		rig.BeforeClose = async closing =>
		{
			if (ReferenceEquals(closing, stale))
			{
				await rig.Pool.ReleaseAsync(spare, succeeded: true);
			}
		};

		// Act
		PooledSession reused = await rig.AcquireAsync(HOST, capacity: 2, TimeSpan.Zero, Ct);
		int inUseWhileHeld = rig.Observer.InUse;
		int idleWhileHeld = rig.Pool.IdleCount;
		await rig.Pool.ReleaseAsync(reused, succeeded: true);

		// Assert
		Assert.Same(spare, reused);
		Assert.Equal(2, rig.Observer.Misses);
		Assert.Equal(1, rig.Observer.Hits);
		Assert.Equal([SessionPoolEviction.Closed], rig.Observer.Evictions);
		Assert.Same(stale, Assert.Single(rig.Closed));
		Assert.Equal(0, idleWhileHeld);
		Assert.Equal(1, inUseWhileHeld);
		Assert.Equal(1, rig.Pool.IdleCount);
		Assert.Equal(0, rig.Observer.InUse);
	}

	/// <summary>
	/// Verifies that a cancellation while the pooled session answers the health check is thrown, and that the session, which the check left in an unknown state, is closed and neither pooled nor counted as in use.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WhenCancelledWhileThePooledSessionAnswersTheHealthCheck_ThrowsAndClosesTheSession()
	{
		// Arrange
		await using SessionPoolRig rig = new();
		PooledSession first = await rig.AcquireAsync(HOST, capacity: 1, TimeSpan.Zero, Ct);
		await rig.Pool.ReleaseAsync(first, succeeded: true);
		using CancellationTokenSource cancellation = new();
		rig.Transports[first.Session].Responder = _ =>
		{
			cancellation.Cancel();
			return [];
		};

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await rig.AcquireAsync(HOST, capacity: 1, TimeSpan.Zero, cancellation.Token));

		// Assert
		Assert.Equal(0, rig.Pool.IdleCount);
		Assert.Same(first, Assert.Single(rig.Closed));
		Assert.Equal([SessionPoolEviction.HealthCheck], rig.Observer.Evictions);
		Assert.Equal(0, rig.Observer.InUse);
		Assert.Equal(0, rig.Observer.Idle);
		Assert.Equal(0, rig.Observer.HealthFailures);
		Assert.Equal(0, rig.Observer.Hits);
	}

	/// <summary>
	/// Verifies that a session which comes back is still closed, not pooled, while another call connects for the same device after the first of two calls that connected at the same time has finished: the second call is still counted as waiting,
	/// and the session is pooled only when no call waits any more.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ReleaseAsync_WhenOneOfTwoCallsThatConnectedTogetherHasFinished_StillClosesTheSessionOfTheDevice()
	{
		// Arrange
		await using SessionPoolRig rig = new();
		PooledSession holder = await rig.AcquireAsync(HOST, capacity: 1, Timeout.InfiniteTimeSpan, Ct);
		Task<PooledSession> one = rig.AcquireAsync(HOST, capacity: 1, Timeout.InfiniteTimeSpan, Ct);
		Task<PooledSession> two = rig.AcquireAsync(HOST, capacity: 1, Timeout.InfiniteTimeSpan, Ct);
		Assert.False(one.IsCompleted);
		Assert.False(two.IsCompleted);

		// Act
		await rig.Pool.ReleaseAsync(holder, succeeded: true);
		Task<PooledSession> firstToConnect = await Task.WhenAny(one, two).WaitAsync(_patience, Ct);
		Task<PooledSession> lastToConnect = ReferenceEquals(firstToConnect, one) ? two : one;
		PooledSession first = await firstToConnect;
		await rig.Pool.ReleaseAsync(first, succeeded: true);
		int idleWhileTheOtherCallWaits = rig.Pool.IdleCount;
		int discardsWhileTheOtherCallWaits = rig.Observer.Discards;
		PooledSession last = await lastToConnect.WaitAsync(_patience, Ct);
		await rig.Pool.ReleaseAsync(last, succeeded: true);

		// Assert
		Assert.Equal(0, idleWhileTheOtherCallWaits);
		Assert.Equal(2, discardsWhileTheOtherCallWaits);
		Assert.Equal(1, rig.Pool.IdleCount);
		Assert.Equal(2, rig.Observer.Discards);
		Assert.Equal(2, rig.Closed.Count);
	}

	/// <summary>
	/// Verifies that a timer tick that comes while a sweep is still closing a session does not start another sweep: a session of another device that went stale in the meantime stays in the pool, the disposal of the pool stops the timer and closes
	/// the idle sessions itself, and still waits for the close that is running.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Timer_WhenATickComesWhileASweepIsClosing_DoesNotStartAnotherSweep()
	{
		// Arrange
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int closesOfTheFirst = 0;
		await using SessionPoolRig rig = new(options: new SessionPoolOptions { Enabled = true, IdleTimeout = _idleTimeout });
		PooledSession first = await rig.AcquireAsync(HOST, capacity: 1, TimeSpan.Zero, Ct);
		rig.BeforeClose = async closing =>
		{
			if (ReferenceEquals(closing, first))
			{
				_ = Interlocked.Increment(ref closesOfTheFirst);
				_ = entered.TrySetResult();
				await gate.Task;
			}
		};

		try
		{
			await rig.Pool.ReleaseAsync(first, succeeded: true);
			rig.Time.Advance(_idleTimeout + TimeSpan.FromSeconds(1));
			await entered.Task.WaitAsync(_patience, Ct);
			PooledSession second = await rig.AcquireAsync(OTHER_HOST, capacity: 1, TimeSpan.Zero, Ct);
			await rig.Pool.ReleaseAsync(second, succeeded: true);

			// Act
			rig.Time.Advance(_idleTimeout * 2);
			int idleWhileTheSweepCloses = rig.Pool.IdleCount;
			Task disposal = rig.Pool.DisposeAsync().AsTask();
			bool disposedWhileTheSweepCloses = disposal.IsCompleted;
			gate.SetResult();
			await disposal.WaitAsync(_patience, Ct);

			// Assert
			Assert.Equal(1, idleWhileTheSweepCloses);
			Assert.False(disposedWhileTheSweepCloses);
			Assert.Equal(1, closesOfTheFirst);
			Assert.Equal([SessionPoolEviction.IdleTimeout, SessionPoolEviction.Disposed], rig.Observer.Evictions);
			Assert.Equal(2, rig.Closed.Count);
			Assert.Contains(first, rig.Closed);
			Assert.Contains(second, rig.Closed);
		}
		finally
		{
			_ = gate.TrySetResult();
		}
	}
}
