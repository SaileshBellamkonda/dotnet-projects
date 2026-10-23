// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Tests of <see cref="BoundedCloser"/> when a teardown finishes in the instant between the expiry of the close limit and the handling of it, and of the construction from no options.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BoundedCloserTimerRaceTests
{
	/// <summary>
	/// Verifies that a teardown that finished when the expiry is handled counts as finished: nothing is reported as abandoned.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheTeardownFinishesAsTheLimitExpires_IsNotAnAbandonment()
	{
		// Arrange
		TaskCompletionSource teardown = new();
		List<string> abandoned = [];
		CapturingLogger logger = new();
		ExpiringTimeProvider time = new(() =>
		{
			// Without a context of its own the awaiter of the teardown runs inside SetResult, so it has finished when this returns.
			SynchronizationContext? context = SynchronizationContext.Current;
			SynchronizationContext.SetSynchronizationContext(null);
			teardown.SetResult();
			SynchronizationContext.SetSynchronizationContext(context);
		});
		BoundedCloser closer = new(TimeSpan.FromSeconds(1), time, logger, "sw01.example.com", 22, "linux", abandoned.Add);

		// Act
		bool finished = await closer.RunAsync(() => teardown.Task);

		// Assert
		Assert.True(finished);
		Assert.Empty(abandoned);
		Assert.Empty(logger.Entries);
		Assert.Equal(0, closer.RunningCount);
	}

	/// <summary>
	/// Verifies that a closer cannot be made from no options.
	/// </summary>
	[Fact]
	public void Constructor_WithoutOptions_Throws() => Assert.Throws<ArgumentNullException>(static () => new BoundedCloser(null!));

	// A clock whose timers expire as they are created: the callback fails the wait first, and then the test finishes the work before the wait is observed.
	private sealed class ExpiringTimeProvider(Action afterExpiry) : TimeProvider
	{
		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			callback(state);
			afterExpiry();
			return new ExpiredTimer();
		}

		private sealed class ExpiredTimer : ITimer
		{
			public bool Change(TimeSpan dueTime, TimeSpan period) => false;

			public void Dispose()
			{
			}

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}
}
