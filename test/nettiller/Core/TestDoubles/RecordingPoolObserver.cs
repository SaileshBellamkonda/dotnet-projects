// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="ISessionPoolObserver"/> that counts what the pool reports, so a test can judge the numbers the telemetry and the health counters are fed with.
/// </summary>
internal sealed class RecordingPoolObserver : ISessionPoolObserver
{
	private readonly Lock _gate = new();

	private readonly List<SessionPoolEviction> _evictions = [];

	private readonly List<Exception> _sweepFailures = [];

	private readonly TaskCompletionSource<Exception> _nextSweepFailure = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _hits;

	private int _misses;

	private int _discards;

	private int _healthFailures;

	private int _idle;

	private int _inUse;

	/// <summary>Gets how many reuses passed the health check.</summary>
	public int Hits => Volatile.Read(ref _hits);

	/// <summary>Gets how many calls connected anew.</summary>
	public int Misses => Volatile.Read(ref _misses);

	/// <summary>Gets how many sessions came back and were closed instead of pooled.</summary>
	public int Discards => Volatile.Read(ref _discards);

	/// <summary>Gets how many health checks failed.</summary>
	public int HealthFailures => Volatile.Read(ref _healthFailures);

	/// <summary>Gets the idle sessions now.</summary>
	public int Idle => Volatile.Read(ref _idle);

	/// <summary>Gets the sessions that calls hold now.</summary>
	public int InUse => Volatile.Read(ref _inUse);

	/// <summary>Gets the reasons of the evictions, in order.</summary>
	public IReadOnlyList<SessionPoolEviction> Evictions
	{
		get
		{
			lock (_gate)
			{
				return [.. _evictions];
			}
		}
	}

	/// <summary>Gets the exceptions of the sweeps that failed, in order.</summary>
	public IReadOnlyList<Exception> SweepFailures
	{
		get
		{
			lock (_gate)
			{
				return [.. _sweepFailures];
			}
		}
	}

	/// <summary>Gets a task that completes with the exception of the first sweep that failed, so a test can wait for a sweep that runs on a timer without polling.</summary>
	public Task<Exception> NextSweepFailure => _nextSweepFailure.Task;

	/// <inheritdoc/>
	public void Hit(string deviceType) => Interlocked.Increment(ref _hits);

	/// <inheritdoc/>
	public void Miss(string deviceType) => Interlocked.Increment(ref _misses);

	/// <inheritdoc/>
	public void Evicted(string deviceType, SessionPoolEviction reason)
	{
		lock (_gate)
		{
			_evictions.Add(reason);
		}
	}

	/// <inheritdoc/>
	public void Discarded(string deviceType) => Interlocked.Increment(ref _discards);

	/// <inheritdoc/>
	public void HealthCheckFailed(string deviceType) => Interlocked.Increment(ref _healthFailures);

	/// <inheritdoc/>
	public void SweepFailed(Exception exception)
	{
		lock (_gate)
		{
			_sweepFailures.Add(exception);
		}

		_ = _nextSweepFailure.TrySetResult(exception);
	}

	/// <inheritdoc/>
	public void IdleChanged(int delta) => Interlocked.Add(ref _idle, delta);

	/// <inheritdoc/>
	public void InUseChanged(int delta) => Interlocked.Add(ref _inUse, delta);
}
