// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>
/// The one scheduler of a page. It runs at most four queries at a time, never overlaps two refreshes, waits longer while
/// the source throttles or fails, holds while the page is hidden and stops when a sign-in is required.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A loop or query that is just ending may still use them; neither holds an operating system handle.")]
public sealed class RefreshScheduler : IDisposable
{
	/// <summary>The largest number of queries in flight.</summary>
	public const int MAXIMUM_CONCURRENCY = 4;

	private const int MAXIMUM_BACK_OFF = 8;
	private const double JITTER_SHARE = 0.1;

	private readonly TimeProvider _timeProvider;
	private readonly Func<double> _jitter;
	private readonly SemaphoreSlim _slots = new(MAXIMUM_CONCURRENCY, MAXIMUM_CONCURRENCY);
	private readonly CancellationTokenSource _disposed = new();
	private readonly Lock _gate = new();
	private TaskCompletionSource _asked = NewSignal();
	private TaskCompletionSource? _paused;
	private bool _running;

	/// <summary>Initializes a new instance of the <see cref="RefreshScheduler"/> class.</summary>
	/// <param name="timeProvider">The clock.</param>
	/// <param name="jitter">A number from 0 to 1 that lengthens a wait by up to a tenth, so that pages do not refresh together; random by default.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="timeProvider"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Spreads refreshes over time; nothing depends on it being unpredictable.")]
	public RefreshScheduler(TimeProvider timeProvider, Func<double>? jitter = null)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);
		_timeProvider = timeProvider;
		_jitter = jitter ?? Random.Shared.NextDouble;
	}

	/// <summary>Runs queries, four at a time.</summary>
	/// <param name="queries">The queries.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the results in the order of the queries. A query that threw has a failed result.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="queries"/> is <see langword="null"/>.</exception>
	public async Task<IReadOnlyList<DataResult>> RunAsync(IReadOnlyList<Func<CancellationToken, ValueTask<DataResult>>> queries, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(queries);

		return await Task.WhenAll(queries.Select(query => RunOneAsync(query, cancellationToken))).ConfigureAwait(false);
	}

	/// <summary>Refreshes now and then after every interval, until a result requires a sign-in, the scheduler is disposed or the token is cancelled.</summary>
	/// <param name="interval">The wait between the end of a refresh and the next one; zero or less to refresh only when asked.</param>
	/// <param name="refresh">Makes one refresh and returns its results.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="refresh"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the scheduler already refreshes.</exception>
	/// <remarks>Cancelling the token or disposing the scheduler ends the call with an <see cref="OperationCanceledException"/>.</remarks>
	public async Task RunPeriodicAsync(TimeSpan interval, Func<CancellationToken, Task<IReadOnlyList<DataResult>>> refresh, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(refresh);

		lock (_gate)
		{
			if (_running)
			{
				throw new InvalidOperationException("The scheduler already refreshes.");
			}

			_running = true;
		}

		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposed.Token);
		CancellationToken stop = linked.Token;
		int backOff = 1;

		try
		{
			while (true)
			{
				await WaitWhilePausedAsync(stop).ConfigureAwait(false);
				stop.ThrowIfCancellationRequested();
				Task asked;

				lock (_gate)
				{
					_asked = NewSignal();
					asked = _asked.Task;
				}

				IReadOnlyList<DataResult> results = await refresh(stop).ConfigureAwait(false);

				if (results.Any(static result => result.Status == DataStatus.SignInRequired))
				{
					return;
				}

				backOff = results.Any(static result => result.Status is DataStatus.Throttled or DataStatus.Failed)
					? Math.Min(backOff * 2, MAXIMUM_BACK_OFF)
					: 1;
				await WaitAsync(Delay(interval, backOff, results), asked, stop).ConfigureAwait(false);
			}
		}
		finally
		{
			lock (_gate)
			{
				_running = false;
			}
		}
	}

	/// <summary>Holds refreshing, as when the page is hidden. A refresh in flight finishes.</summary>
	public void Pause()
	{
		lock (_gate)
		{
			_paused ??= NewSignal();
		}
	}

	/// <summary>Ends a pause. A refresh that fell due meanwhile starts at once.</summary>
	public void Resume()
	{
		TaskCompletionSource? paused;

		lock (_gate)
		{
			paused = _paused;
			_paused = null;
		}

		paused?.TrySetResult();
	}

	/// <summary>Ends the current wait, so that the next refresh starts without it.</summary>
	public void RefreshNow()
	{
		lock (_gate)
		{
			_asked.TrySetResult();
		}
	}

	/// <summary>Stops refreshing.</summary>
	public void Dispose()
	{
		_disposed.Cancel();
	}

	private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	private TimeSpan? Delay(TimeSpan interval, int backOff, IReadOnlyList<DataResult> results)
	{
		if (interval <= TimeSpan.Zero)
		{
			return null;
		}

		TimeSpan delay = interval * backOff;

		foreach (DataResult result in results)
		{
			if (result.RetryAfter is { } retryAfter && retryAfter > delay)
			{
				delay = retryAfter;
			}
		}

		return delay + (delay * (JITTER_SHARE * _jitter()));
	}

	private async Task WaitAsync(TimeSpan? delay, Task asked, CancellationToken cancellationToken)
	{
		if (delay is not { } wait)
		{
			await asked.WaitAsync(cancellationToken).ConfigureAwait(false);

			return;
		}

		using CancellationTokenSource timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task elapsed = Task.Delay(wait, _timeProvider, timer.Token);
		await Task.WhenAny(elapsed, asked).ConfigureAwait(false);
		await timer.CancelAsync().ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();
	}

	private async Task WaitWhilePausedAsync(CancellationToken cancellationToken)
	{
		Task? paused;

		lock (_gate)
		{
			paused = _paused?.Task;
		}

		if (paused is not null)
		{
			await paused.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A data source is a plugin; its failure is one widget's failed result, not the end of refreshing.")]
	private async Task<DataResult> RunOneAsync(Func<CancellationToken, ValueTask<DataResult>> query, CancellationToken cancellationToken)
	{
		await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			return await query(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			return DataResult.Failure(DataStatus.Failed, _timeProvider.GetUtcNow());
		}
		finally
		{
			_slots.Release();
		}
	}
}
