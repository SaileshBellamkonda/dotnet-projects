// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Waits for the work of a fleet test that runs on the thread pool, without a sleep: it yields until a condition holds, and fails the test when the test is cancelled before it does.
/// </summary>
internal static class FleetWait
{
	/// <summary>Yields until <paramref name="condition"/> holds.</summary>
	/// <param name="condition">What to wait for.</param>
	/// <param name="what">What the test waited for, for the failure message.</param>
	/// <returns>A task that completes when the condition holds.</returns>
	/// <remarks>The only limit is the cancellation of the test (<see cref="TestContext.CancellationToken"/>), which the timeout of the test raises: a test that works never waits long, and a test that hangs fails there instead of holding the shared test lock.</remarks>
	public static async Task UntilAsync(Func<bool> condition, string what)
	{
		ArgumentNullException.ThrowIfNull(condition);

		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		while (!condition())
		{
			if (cancellationToken.IsCancellationRequested)
			{
				Assert.Fail($"The work did not finish before the test was cancelled: {what}.");
			}

			await Task.Yield();
		}
	}

	/// <summary>Lets the work that is ready to run on the thread pool run, so that a test can see that something did not happen.</summary>
	/// <returns>A task that completes after many turns of the thread pool.</returns>
	public static async Task SettleAsync()
	{
		for (int turn = 0; turn < 2_000; turn++)
		{
			await Task.Yield();
		}
	}
}

/// <summary>
/// Counts how many callers are inside a section at the same time, and the most that ever were.
/// </summary>
internal sealed class ConcurrencyProbe
{
	private readonly Lock _gate = new();

	private int _current;

	private int _max;

	private int _entered;

	/// <summary>Gets how many callers are inside now.</summary>
	public int Current
	{
		get
		{
			lock (_gate)
			{
				return _current;
			}
		}
	}

	/// <summary>Gets the most callers that were inside at the same time.</summary>
	public int Max
	{
		get
		{
			lock (_gate)
			{
				return _max;
			}
		}
	}

	/// <summary>Gets how many callers entered in all.</summary>
	public int Entered
	{
		get
		{
			lock (_gate)
			{
				return _entered;
			}
		}
	}

	/// <summary>Enters the section.</summary>
	/// <returns>A scope that leaves the section when it is disposed.</returns>
	public IDisposable Enter()
	{
		lock (_gate)
		{
			_entered++;
			_current++;
			_max = Math.Max(_max, _current);
		}

		return new Scope(this);
	}

	private void Leave()
	{
		lock (_gate)
		{
			_current--;
		}
	}

	private sealed class Scope(ConcurrencyProbe probe) : IDisposable
	{
		/// <inheritdoc/>
		public void Dispose() => probe.Leave();
	}
}

/// <summary>
/// A clock whose first read of the time blocks until a test releases it, to hold one worker of a run in the moment between taking a target and starting it while the rest of the run goes on.
/// </summary>
/// <remarks>
/// The runner reads the clock when it starts a target, so the worker that reads it first stops there with a target taken and not started. It blocks the thread of the worker, not the test: the run has to start its workers on
/// threads of their own for a test to reach this point. Every later read returns the time of the system clock at once.
/// </remarks>
/// <param name="cancellationToken">The token that ends the wait when the test is cancelled.</param>
internal sealed class ClockThatBlocksTheFirstRead(CancellationToken cancellationToken) : TimeProvider, IDisposable
{
	private readonly ManualResetEventSlim _release = new();

	private int _reads;

	private volatile bool _blocked;

	/// <summary>Gets whether a worker is blocked in its first read.</summary>
	/// <value><see langword="true"/> once the first read has started to wait.</value>
	public bool IsBlocked => _blocked;

	/// <summary>Lets the blocked read return.</summary>
	public void Release() => _release.Set();

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow()
	{
		if (Interlocked.Increment(ref _reads) == 1)
		{
			_blocked = true;
			_release.Wait(cancellationToken);
		}

		return base.GetUtcNow();
	}

	/// <inheritdoc/>
	public void Dispose() => _release.Dispose();
}
