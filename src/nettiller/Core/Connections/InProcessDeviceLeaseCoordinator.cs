// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The default <see cref="IDeviceLeaseCoordinator"/>: counts the sessions that the clients of one service provider hold to each device.
/// </summary>
/// <remarks>
/// <para>
/// One singleton per service provider, shared by every credential domain of it, so two domains that reach the same device share its sessions. Each key has its own counting semaphore whose capacity is the one of the
/// request that created it; the capacity of an existing entry does not change while sessions hold or wait for it. An entry exists only while a caller holds or waits for a slot, so the table cannot
/// grow without bound. Waiting is bounded: a caller that cannot get its slots in time fails with a <see cref="DeviceBusyException"/>.
/// </para>
/// <para>
/// An acquisition of several slots (a file transfer: the shell and the file channel) takes all of them as one. Taking them one after the other would be a hold-and-wait: with two slots and two such
/// operations, each could hold one and wait for the other's, and with <see cref="Timeout.InfiniteTimeSpan"/> as the wait limit that never ends. So one such acquisition at a time collects its slots
/// (the others wait for their turn without holding any), and while it waits for the last slots it holds only what plain operations, which never wait while they hold a slot, give back. The wait limit is
/// shared by the whole acquisition, and a slot already taken is given back when a later one cannot be.
/// </para>
/// <para>
/// The fencing token is one counter for the whole coordinator, so it increases with every grant and therefore for every key. A lease of this coordinator cannot be lost: its <see cref="DeviceLease.LostToken"/>
/// never fires, and <see cref="DeviceLeaseRequest.Ttl"/> and <see cref="DeviceLeaseRequest.FailurePolicy"/> have no effect. The limit is local to the service provider (two providers in one process do not share it); coordinating several workers is the job of a
/// coordinator that shares a store.
/// </para>
/// <para>
/// <b>A default group.</b> <c>AddNetTiller</c> provides this coordinator, once for a service collection, unless the application registered a coordinator before it. It is an exclusive default: <c>RemoveDefaults</c> leaves it and no verb removes it;
/// selecting another coordinator (<see cref="NetTillerBuilderExtensions.UseLeaseCoordinator{T}"/>) replaces it, and <see cref="NetTillerBuilderExtensions.UseInProcessLeases"/> selects it again.
/// </para>
/// </remarks>
internal sealed class InProcessDeviceLeaseCoordinator : IDeviceLeaseCoordinator
{
	private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

	private readonly Lock _sync = new();

	private readonly TimeProvider _timeProvider;

	private long _lastFence;

	/// <summary>Initializes a new instance of the <see cref="InProcessDeviceLeaseCoordinator"/> class.</summary>
	/// <param name="timeProvider">The time source that measures wait limits, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	internal InProcessDeviceLeaseCoordinator(TimeProvider? timeProvider = null)
	{
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <summary>Gets the number of devices that currently have a slot held or awaited.</summary>
	/// <value>Zero when the coordinator is idle.</value>
	internal int TrackedKeyCount
	{
		get
		{
			lock (_sync)
			{
				return _entries.Count;
			}
		}
	}

	/// <inheritdoc/>
	public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		request.ThrowIfInvalid();
		cancellationToken.ThrowIfCancellationRequested();

		string key = request.Key.Trim();
		Entry entry;
		lock (_sync)
		{
			if (!_entries.TryGetValue(key, out Entry? existing))
			{
				existing = new Entry(request.Capacity);
				_entries.Add(key, existing);
			}

			existing.References++;
			entry = existing;
		}

		int wanted = Math.Min(request.Slots, entry.Capacity);
		int held = 0;
		bool turn = false;
		bool acquired = false;
		try
		{
			using Budget budget = new(request.WaitTimeout, _timeProvider, cancellationToken);

			// One acquisition of several slots at a time: the others wait here holding nothing, so two of them can never hold one slot each and wait for the other's.
			if (wanted > 1)
			{
				turn = await TakeAsync(entry.Turn, budget, cancellationToken).ConfigureAwait(false);
				if (!turn)
				{
					throw Busy(key, entry.Capacity, wanted, request.WaitTimeout);
				}
			}

			while (held < wanted)
			{
				if (!await TakeAsync(entry.Semaphore, budget, cancellationToken).ConfigureAwait(false))
				{
					throw Busy(key, entry.Capacity, wanted, request.WaitTimeout);
				}

				held++;
			}

			acquired = true;
			int count = held;
			return new DeviceLease(
				key,
				count,
				Interlocked.Increment(ref _lastFence),
				() =>
				{
					Release(key, entry, count);
					return ValueTask.CompletedTask;
				});
		}
		finally
		{
			if (turn)
			{
				_ = entry.Turn.Release();
			}

			if (!acquired)
			{
				// A slot taken before a later one could not be is given back, and the caller's reference to the entry with it.
				if (held > 0)
				{
					_ = entry.Semaphore.Release(held);
				}

				Unreference(key, entry);
			}
		}
	}

	/// <summary>Takes one count of a semaphore: at once when it is free, else by waiting within what is left of the shared wait limit.</summary>
	/// <returns><see langword="true"/> when the count was taken; <see langword="false"/> when the wait limit ended first (or the limit allows no wait). The caller's own cancellation throws.</returns>
	private static async ValueTask<bool> TakeAsync(SemaphoreSlim semaphore, Budget budget, CancellationToken cancellationToken)
	{
		if (semaphore.Wait(0, cancellationToken))
		{
			return true;
		}

		if (!budget.MayWait)
		{
			return false;
		}

		try
		{
			await semaphore.WaitAsync(budget.Token).ConfigureAwait(false);
			return true;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The wait limit, not the caller, ended the wait.
			return false;
		}
	}

	private static DeviceBusyException Busy(string key, int capacity, int slots, TimeSpan timeout) =>
		new(
			(slots > 1
				? $"The device '{key}' is busy: {slots} of its {capacity} session slot(s) are needed at once (a file transfer holds the shell and the file channel) and they are not all free in this process."
				: $"The device '{key}' is busy: all {capacity} session slot(s) are in use in this process.") +
			(timeout > TimeSpan.Zero ? $" Gave up waiting after {timeout.TotalSeconds:0.###} seconds." : string.Empty));

	private void Release(string key, Entry entry, int count)
	{
		_ = entry.Semaphore.Release(count);
		Unreference(key, entry);
	}

	private void Unreference(string key, Entry entry)
	{
		lock (_sync)
		{
			entry.References--;
			if (entry.References == 0)
			{
				_ = _entries.Remove(key);
				entry.Semaphore.Dispose();
				entry.Turn.Dispose();
			}
		}
	}

	private sealed class Entry(int capacity)
	{
		public int Capacity { get; } = capacity;

		public SemaphoreSlim Semaphore { get; } = new(capacity, capacity);

		/// <summary>Gets the semaphore that lets one acquisition of several slots collect them at a time.</summary>
		public SemaphoreSlim Turn { get; } = new(1, 1);

		public int References { get; set; }
	}

	/// <summary>The wait limit of one acquisition, shared by everything the acquisition waits for; its timer starts with the first wait.</summary>
	private sealed class Budget(TimeSpan timeout, TimeProvider timeProvider, CancellationToken cancellationToken) : IDisposable
	{
		private CancellationTokenSource? _timeoutSource;

		private CancellationTokenSource? _linked;

		public bool MayWait => timeout > TimeSpan.Zero || timeout == Timeout.InfiniteTimeSpan;

		public CancellationToken Token
		{
			get
			{
				if (_linked is null)
				{
					_timeoutSource = new CancellationTokenSource(timeout, timeProvider);
					_linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _timeoutSource.Token);
				}

				return _linked.Token;
			}
		}

		public void Dispose()
		{
			_linked?.Dispose();
			_timeoutSource?.Dispose();
		}
	}
}
