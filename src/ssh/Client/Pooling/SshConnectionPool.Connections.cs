// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Client.Pooling;

// Who is served, when a connection is made and when one ends. The callers of these hold the lock.
// Specification: none (GoldBull design).
internal sealed partial class SshConnectionPool
{
	// Those who wait are taken in the order they came, so that nothing one of them could use goes to a later one.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy's failure is that caller's failure.")]
	private void Serve()
	{
		foreach (SshPoolEntry lost in _entries.Where(static entry => entry.Connection?.Closed.IsCompleted == true).ToArray())
		{
			Lose(lost);
		}

		foreach (SshPoolEntry entry in _entries)
		{
			entry.Promised = 0;
		}

		LinkedListNode<SshPoolWaiter>? next;

		for (LinkedListNode<SshPoolWaiter>? node = _waiting.First; node is not null; node = next)
		{
			next = node.Next;

			try
			{
				Serve(node.Value);
			}
			catch (Exception failure)
			{
				Fail(node.Value, failure);
			}
		}
	}

	// Only when a caller gives up: a login stopped half way looks like a failed one to a server, so a connect whose
	// caller found a place elsewhere goes on and is kept.
	private void GiveUpUnwantedConnects()
	{
		foreach (SshPoolEntry unwanted in _entries.Where(static entry => entry.Connection is null && entry.Promised == 0 && entry.Restore is null).ToArray())
		{
			Retire(unwanted);
		}
	}

	private void Serve(SshPoolWaiter waiter)
	{
		waiter.Awaits = null;

		if (_entries.FirstOrDefault(entry => Usable(entry, waiter)) is SshPoolEntry free)
		{
			Grant(free, waiter);

			return;
		}

		SshPoolEntry? making = _entries.FirstOrDefault(
			entry => entry.Connection is null && entry.Key.Serves(waiter.Key) && entry.Promised < _mostPlaces);

		if (making is null && MakeRoom(waiter.Key))
		{
			making = Add(waiter.Key, restore: null);
			SshPoolEntry made = making;
			Track(StartIn(waiter.Context, () => Task.Run(() => ConnectAsync(made))));
		}

		if (making is not null)
		{
			making.Promised++;
			waiter.Awaits = making;
		}
		else if (waiter.Refusal is not null)
		{
			Fail(waiter, waiter.Refusal);
		}
		else if (waiter.Expired)
		{
			Fail(waiter, new SshPoolExhaustedException("No place in the pool came free in time."));
		}
		else if (waiter.Timer is null && _rentTimeout != Timeout.InfiniteTimeSpan)
		{
			waiter.Timer = _clock.CreateTimer(Expire, waiter, _rentTimeout, Timeout.InfiniteTimeSpan);
		}
	}

	// A new connection is held to the keys of what was lost.
	private SshPoolEntry Add(SshPoolKey key, SshPoolRestore? restore)
	{
		SshPoolEntry entry = new(key) { Restore = restore };
		entry.Pinned.AddRange(RestoreOf(key)?.HostKeys ?? []);
		_entries.Add(entry);

		return entry;
	}

	// Work of the pool starts on whichever thread found the reason for it, which can be another caller's: it takes the
	// context it is given, and none when it is given none.
	private static TTask StartIn<TTask>(ExecutionContext? context, Func<TTask> start)
		where TTask : Task
	{
		if (context is null)
		{
			if (ExecutionContext.IsFlowSuppressed())
			{
				return start();
			}

			using (ExecutionContext.SuppressFlow())
			{
				return start();
			}
		}

		TTask? started = null;
		ExecutionContext.Run(context, _ => started = start(), null);

		return started!;
	}

	private bool Usable(SshPoolEntry entry, SshPoolWaiter waiter)
	{
		int places = waiter.ForChannel ? Math.Min(_mostPlaces, entry.ChannelPlaces) : _mostPlaces;

		// The first use of a connection is not a reuse, so the policy has no say in it.
		return entry.Connection is not null
			&& entry.Key.Serves(waiter.Key)
			&& entry.Places < places
			&& !waiter.Excluded.Contains(entry)
			&& (!entry.Lent || _policy.CanReuse(new SshPooledConnectionInfo
			{
				Identity = entry.Key.Identity,
				Leases = entry.Places,
				Established = entry.Established,
				LastUsed = entry.LastUsed,
			}));
	}

	private void Grant(SshPoolEntry entry, SshPoolWaiter waiter)
	{
		waiter.Reused = entry.Lent;
		waiter.Verified = entry.JustMade;
		entry.Lent = true;
		entry.Places++;
		entry.IdleTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		Take(waiter);
		waiter.Granted.TrySetResult(entry);
	}

	private void Take(SshPoolWaiter waiter)
	{
		_waiting.Remove(waiter.Node!);
		waiter.Timer?.Dispose();
		waiter.Timer = null;
	}

	private void Fail(SshPoolWaiter waiter, Exception failure)
	{
		Take(waiter);
		waiter.Granted.TrySetException(failure);
	}

	private void Expire(object? state)
	{
		SshPoolWaiter waiter = (SshPoolWaiter)state!;

		lock (_gate)
		{
			if (waiter.Node?.List is not null)
			{
				waiter.Expired = true;
				Serve();
			}
		}
	}

	// An unused connection gives way when a bound leaves no room for the one that is wanted.
	private bool MakeRoom(SshPoolKey wanted)
	{
		if (_entries.Count(entry => entry.Key.SameIdentity(wanted)) >= _mostOfOneIdentity
			&& !RetireIdle(entry => entry.Key.SameIdentity(wanted)))
		{
			return false;
		}

		return _entries.Count < _mostConnections || RetireIdle(static _ => true);
	}

	private bool RetireIdle(Func<SshPoolEntry, bool> among)
	{
		SshPoolEntry? idle = _entries
			.Where(entry => entry.Connection is not null && entry.Places == 0 && among(entry))
			.MinBy(static entry => entry.LastUsed);

		if (idle is not null)
		{
			Retire(idle);
		}

		return idle is not null;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a connect fails with is what its waiters get.")]
	private async Task<Exception?> ConnectAsync(SshPoolEntry entry)
	{
		ISshConnection connection;

		try
		{
			connection = await _client.ConnectAsync(entry.Key.Identity, entry.Key.Settings, () => PinnedFor(entry), entry.Connecting.Token)
				.ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			lock (_gate)
			{
				if (failure is SshHostKeyException && entry.Pinned.Count > 0)
				{
					KeepKeys(entry);
				}

				if (!entry.Retired)
				{
					Retire(entry);

					// All that were counted on it fail with it: one refused login is not tried once for each of them.
					foreach (SshPoolWaiter waiter in _waiting.Where(waiter => waiter.Awaits == entry).ToArray())
					{
						Fail(waiter, failure);
					}

					Serve();
				}
			}

			return failure;
		}

		bool wanted;

		lock (_gate)
		{
			wanted = !entry.Retired;

			if (wanted)
			{
				entry.Connection = connection;
				entry.Established = entry.LastUsed = _clock.GetUtcNow();
				entry.IdleSince = entry.Restore?.UnusedSince ?? _clock.GetTimestamp();

				// A loss from here on is a new one.
				if (entry.Restore is not null)
				{
					_restores.Remove(entry.Restore);
				}

				_restores.RemoveAll(restore => restore.KeepsKeys && restore.Key.SameIdentity(entry.Key));

				// Those served now were waiting for this connection, whose key was verified a moment ago.
				entry.JustMade = true;
				Serve();
				entry.JustMade = false;

				if (entry.Places == 0 && !entry.Retired)
				{
					ArmIdle(entry);
				}
			}
		}

		if (!wanted)
		{
			await connection.DisposeAsync().ConfigureAwait(false);

			return new OperationCanceledException("The connection is no longer wanted.");
		}

		_ = connection.Closed.ContinueWith(_ => Lost(entry), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

		return null;
	}

	private SshPublicKey[] PinnedFor(SshPoolEntry entry)
	{
		lock (_gate)
		{
			return [.. entry.Pinned];
		}
	}

	private void Lost(SshPoolEntry entry)
	{
		lock (_gate)
		{
			if (!entry.Retired)
			{
				Lose(entry);
				Serve();
			}
		}
	}

	// Ends the connection once nobody has used it for the idle time, counted from the time the entry holds: for one made
	// in place of a lost connection, that goes back to the lost one.
	private void ArmIdle(SshPoolEntry entry)
	{
		if (_idleTimeout != Timeout.InfiniteTimeSpan)
		{
			entry.IdleTimer ??= _clock.CreateTimer(IdleExpired, entry, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
			TimeSpan left = _idleTimeout - _clock.GetElapsedTime(entry.IdleSince);
			entry.IdleTimer.Change(TimeSpan.FromMilliseconds(Math.Max(1, left.TotalMilliseconds)), Timeout.InfiniteTimeSpan);
		}
	}

	private void IdleExpired(object? state)
	{
		SshPoolEntry entry = (SshPoolEntry)state!;

		lock (_gate)
		{
			if (entry.Retired || entry.Places > 0)
			{
				return;
			}

			// A timer can fire a little early, and a call can be under way for an idle time that has since begun anew.
			TimeSpan left = _idleTimeout - _clock.GetElapsedTime(entry.IdleSince);

			if (left > TimeSpan.Zero)
			{
				entry.IdleTimer!.Change(TimeSpan.FromMilliseconds(Math.Max(1, left.TotalMilliseconds)), Timeout.InfiniteTimeSpan);
			}
			else
			{
				Retire(entry);
				Serve();
			}
		}
	}

	private void Retire(SshPoolEntry entry, bool keyRefused = false)
	{
		_entries.Remove(entry);
		entry.Retired = true;
		entry.IdleTimer?.Dispose();

		if (entry.Connection is ISshConnection connection)
		{
			entry.Connecting.Dispose();
			Track(Task.Run(() => CloseAsync(connection, keyRefused)));
		}
		else
		{
			_ = entry.Connecting.CancelAsync();
		}
	}

	private static async Task CloseAsync(ISshConnection connection, bool keyRefused)
	{
		if (keyRefused)
		{
			await connection.DisconnectAsync(SshDisconnectReason.HostKeyNotVerifiable).ConfigureAwait(false);
		}

		await connection.DisposeAsync().ConfigureAwait(false);
	}

	private void Track(Task task)
	{
		_running.RemoveAll(static running => running.IsCompleted);
		_running.Add(task);
	}
}
