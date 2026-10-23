// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of disposing a <see cref="SessionPool"/> while a sweep is closing sessions: the disposal ends when the closes of the sweep end, so a client that is disposed has no session left open.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionPoolDisposeSweepTests
{
	private static readonly TimeSpan _pastTheSecondTick = TimeSpan.FromSeconds(61);

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that disposing the pool does not complete while a sweep is still closing a session it took out of the pool, and completes when that close ends.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhileASweepIsClosingASession_WaitsForTheClose()
	{
		// Arrange
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using SessionPoolRig rig = new(async _ =>
		{
			entered.SetResult();
			await gate.Task;
		});
		PooledSession pooled = await rig.AcquireAsync(Ct);
		await rig.Pool.ReleaseAsync(pooled, succeeded: true);
		rig.Time.Advance(_pastTheSecondTick);
		await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);

		// Act
		Task dispose = rig.Pool.DisposeAsync().AsTask();
		bool completedWhileTheCloseWaits = dispose.IsCompleted;
		gate.SetResult();
		await dispose.WaitAsync(TimeSpan.FromSeconds(5), Ct);

		// Assert
		Assert.False(completedWhileTheCloseWaits);
		Assert.Same(pooled, Assert.Single(rig.Closed));
		Assert.Equal([SessionPoolEviction.IdleTimeout], rig.Observer.Evictions);
		Assert.Equal(0, rig.Time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that disposing the pool while no sweep runs completes without waiting for anything, and that a second disposal does nothing.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenNoSweepIsRunning_CompletesAtOnce()
	{
		// Arrange
		await using SessionPoolRig rig = new();
		PooledSession pooled = await rig.AcquireAsync(Ct);
		await rig.Pool.ReleaseAsync(pooled, succeeded: true);

		// Act
		await rig.Pool.DisposeAsync();
		await rig.Pool.DisposeAsync();

		// Assert
		Assert.Same(pooled, Assert.Single(rig.Closed));
		Assert.Equal([SessionPoolEviction.Disposed], rig.Observer.Evictions);
	}
}
