// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// An <see cref="IDeviceLeaseStore"/> that delegates to another one, counts the calls it receives, records the claims, and can be told to fail, to answer a renewal with a fixed value, to answer busy with a hint, to give a
/// malformed answer, or to hold a call open until a test lets it go (ignoring the token it was given, as a store with a black-holed connection does). The switches can be changed while a test runs.
/// </summary>
/// <param name="inner">The store that decides when no switch is set.</param>
internal sealed class FaultableLeaseStore(IDeviceLeaseStore inner) : IDeviceLeaseStore
{
	private readonly Lock _gate = new();

	private readonly List<DeviceLeaseClaim> _claims = [];

	private readonly List<(int Count, TaskCompletionSource Reached)> _waiters = [];

	private int _acquireCalls;

	private int _renewCalls;

	private int _releaseCalls;

	/// <summary>Gets or sets what <see cref="TryAcquireAsync"/> throws; <see langword="null"/> for no failure.</summary>
	public Exception? AcquireFailure { get; set; }

	/// <summary>Gets or sets what <see cref="RenewAsync"/> throws; <see langword="null"/> for no failure.</summary>
	public Exception? RenewFailure { get; set; }

	/// <summary>Gets or sets what <see cref="ReleaseAsync"/> throws; <see langword="null"/> for no failure.</summary>
	public Exception? ReleaseFailure { get; set; }

	/// <summary>Gets or sets the answer of every renewal; <see langword="null"/> to ask the inner store.</summary>
	public bool? RenewAnswer { get; set; }

	/// <summary>Gets or sets the hint of a busy answer that the store gives without asking the inner store; <see langword="null"/> to ask the inner store.</summary>
	public TimeSpan? BusyHint { get; set; }

	/// <summary>Gets or sets whether the store answers granted without a grant.</summary>
	public bool GrantedWithoutAGrant { get; set; }

	/// <summary>Gets or sets whether the store answers a claim with <see langword="null"/>.</summary>
	public bool NullAnswer { get; set; }

	/// <summary>Gets or sets whether the store gives the fencing token 0 to the grants it makes.</summary>
	public bool ZeroFence { get; set; }

	/// <summary>Gets or sets the signal that a claim waits for before it answers busy; the claim ignores its token. <see langword="null"/> for no hold.</summary>
	public TaskCompletionSource<DeviceLeaseAcquisition>? AcquireHold { get; set; }

	/// <summary>Gets or sets the signal that a renewal waits for before it answers; the renewal ignores its token. <see langword="null"/> for no hold.</summary>
	public TaskCompletionSource<bool>? RenewHold { get; set; }

	/// <summary>Gets or sets the signal that a release waits for before it returns; the release ignores its token. <see langword="null"/> for no hold.</summary>
	public TaskCompletionSource? ReleaseHold { get; set; }

	/// <summary>Gets or sets a callback that runs at the start of every claim, before any switch is looked at.</summary>
	public Action? OnAcquire { get; set; }

	/// <summary>Gets how many claims the store received.</summary>
	public int AcquireCalls => Volatile.Read(ref _acquireCalls);

	/// <summary>Gets how many renewals the store received.</summary>
	public int RenewCalls => Volatile.Read(ref _renewCalls);

	/// <summary>Gets how many releases the store received.</summary>
	public int ReleaseCalls => Volatile.Read(ref _releaseCalls);

	/// <summary>Gets the token the latest claim was given.</summary>
	public CancellationToken LastAcquireToken { get; private set; }

	/// <summary>Gets a snapshot of the claims the store received, in order.</summary>
	public IReadOnlyList<DeviceLeaseClaim> Claims
	{
		get
		{
			lock (_gate)
			{
				return [.. _claims];
			}
		}
	}

	/// <summary>Gets a task that completes once the store has received at least <paramref name="count"/> claims.</summary>
	/// <param name="count">The number of claims.</param>
	/// <returns>The task; it is complete when the store has received that many claims already.</returns>
	public Task AcquireCallReached(int count)
	{
		lock (_gate)
		{
			if (_claims.Count >= count)
			{
				return Task.CompletedTask;
			}

			TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
			_waiters.Add((count, reached));
			return reached.Task;
		}
	}

	/// <inheritdoc/>
	public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default)
	{
		_ = Interlocked.Increment(ref _acquireCalls);
		LastAcquireToken = cancellationToken;
		Record(claim);

		OnAcquire?.Invoke();
		if (AcquireFailure is { } failure)
		{
			throw failure;
		}

		if (AcquireHold is { } hold)
		{
			return new ValueTask<DeviceLeaseAcquisition>(hold.Task);
		}

		if (NullAnswer)
		{
			return ValueTask.FromResult<DeviceLeaseAcquisition>(null!);
		}

		if (GrantedWithoutAGrant)
		{
			return ValueTask.FromResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted });
		}

		if (BusyHint is { } hint)
		{
			return ValueTask.FromResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Busy, RetryAfter = hint });
		}

		return ZeroFence ? AskInnerWithZeroFenceAsync(claim, cancellationToken) : inner.TryAcquireAsync(claim, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		_ = Interlocked.Increment(ref _renewCalls);
		if (RenewFailure is { } failure)
		{
			throw failure;
		}

		if (RenewHold is { } hold)
		{
			return new ValueTask<bool>(hold.Task);
		}

		return RenewAnswer is { } answer ? ValueTask.FromResult(answer) : inner.RenewAsync(grant, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		_ = Interlocked.Increment(ref _releaseCalls);
		if (ReleaseFailure is { } failure)
		{
			throw failure;
		}

		if (ReleaseHold is { } hold)
		{
			return new ValueTask(hold.Task);
		}

		return inner.ReleaseAsync(grant, cancellationToken);
	}

	private async ValueTask<DeviceLeaseAcquisition> AskInnerWithZeroFenceAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken)
	{
		DeviceLeaseAcquisition answer = await inner.TryAcquireAsync(claim, cancellationToken).ConfigureAwait(false);
		return answer.Grant is { } grant ? answer with { Grant = grant with { FenceToken = 0 } } : answer;
	}

	private void Record(DeviceLeaseClaim claim)
	{
		List<TaskCompletionSource> reached = [];
		lock (_gate)
		{
			_claims.Add(claim);
			for (int index = _waiters.Count - 1; index >= 0; index--)
			{
				if (_claims.Count >= _waiters[index].Count)
				{
					reached.Add(_waiters[index].Reached);
					_waiters.RemoveAt(index);
				}
			}
		}

		foreach (TaskCompletionSource waiter in reached)
		{
			_ = waiter.TrySetResult();
		}
	}
}
