// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Connection;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>The pool of one client: lending, giving back and ending.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed partial class SshConnectionPool : ISshConnectionPool
{
	private readonly SshClient _client;
	private readonly ISshPoolPolicy _policy;
	private readonly TimeProvider _clock;
	private readonly int _mostConnections;
	private readonly int _mostOfOneIdentity;
	private readonly int _mostPlaces;
	private readonly int _mostWaiters;
	private readonly TimeSpan _idleTimeout;
	private readonly TimeSpan _rentTimeout;
	private readonly TimeSpan _shutdownTimeout;
	private readonly Lock _gate = new();
	private readonly List<SshPoolEntry> _entries = [];
	private readonly LinkedList<SshPoolWaiter> _waiting = new();

	// The connects and closings that still run, which disposing the pool waits for.
	private readonly List<Task> _running = [];
	private Task? _shutdown;

	private readonly SshReconnectOptions _reconnect;
	private readonly ISshReconnectPolicy _reconnectPolicy;

	// A policy of the application that asks for no delay would make attempts as fast as they fail.
	private readonly TimeSpan _leastDelay;
	private readonly List<SshPoolRestore> _restores = [];
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Attempts that outlast the shutdown use it.")]
	private readonly SemaphoreSlim _attempts;

	// Ends the waits between attempts when the pool closes.
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Attempts that outlast the shutdown use its token.")]
	private readonly CancellationTokenSource _stopping = new();

	public SshConnectionPool(
		SshClient client,
		SshPoolOptions options,
		ISshPoolPolicy? policy,
		SshReconnectOptions reconnect,
		ISshReconnectPolicy? reconnectPolicy,
		TimeProvider clock)
	{
		_reconnect = new SshReconnectOptions
		{
			Enabled = reconnect.Enabled,
			FirstDelay = reconnect.FirstDelay,
			MaximumDelay = reconnect.MaximumDelay,
			MaximumAttempts = reconnect.MaximumAttempts,
			MaximumConcurrentAttempts = reconnect.MaximumConcurrentAttempts,
		};
		_reconnectPolicy = reconnectPolicy ?? new SshBackoffReconnectPolicy(_reconnect);
		_leastDelay = reconnectPolicy is null ? TimeSpan.Zero : TimeSpan.FromMilliseconds(100);
		_attempts = new SemaphoreSlim(reconnect.MaximumConcurrentAttempts);
		_client = client;
		_policy = policy ?? new ReuseAll();
		_clock = clock;
		_mostConnections = options.MaximumConnections;
		_mostOfOneIdentity = options.MaximumConnectionsPerIdentity;
		_mostPlaces = options.MaximumLeasesPerConnection;
		_mostWaiters = options.MaximumWaiters;
		_idleTimeout = options.IdleTimeout;
		_rentTimeout = options.RentTimeout;
		_shutdownTimeout = options.ShutdownTimeout;

		// Read here too, so that a setting of the client that is out of range is known when the pool is made.
		_ = client.CurrentSettings();
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the lease.")]
	public async ValueTask<ISshConnectionLease> RentAsync(SshConnectionIdentity identity, CancellationToken cancellationToken = default)
	{
		SshPoolWaiter waiter = Waiter(identity, forChannel: false);
		bool again = false;

		while (true)
		{
			SshPoolEntry entry = await WaitAsync(waiter, again, cancellationToken).ConfigureAwait(false);

			if (await IsStillTrustedAsync(entry, waiter, cancellationToken).ConfigureAwait(false))
			{
				return new Lease(this, entry);
			}

			again = true;
		}
	}

	public async ValueTask<ISshChannel> OpenChannelAsync(
		SshConnectionIdentity identity,
		string channelType,
		SshChannelOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(channelType);
		SshPoolWaiter waiter = Waiter(identity, forChannel: true);
		bool again = false;

		while (true)
		{
			SshPoolEntry entry = await WaitAsync(waiter, again, cancellationToken).ConfigureAwait(false);

			if (!await IsStillTrustedAsync(entry, waiter, cancellationToken).ConfigureAwait(false))
			{
				again = true;

				continue;
			}

			try
			{
				ISshChannel channel = await entry.Connection!.OpenChannelAsync(channelType, options, cancellationToken).ConfigureAwait(false);

				return Hold(entry, (SshClientChannel)channel);
			}
			catch (SshChannelOpenException refusal) when (refusal.FailureReason == SshChannelOpenFailureReason.ResourceShortage)
			{
				// A server that refuses the only channel of a connection would refuse it on another one too.
				if (!NoteShortage(entry, waiter, refusal))
				{
					throw;
				}
			}
			catch (SshDisconnectedException) when (waiter.Reused)
			{
				// Opening does nothing on the server by itself, so it is safe on another connection.
				Discard(entry);
			}
			catch
			{
				Release(entry);

				throw;
			}

			again = true;
		}
	}

	public ValueTask DisposeAsync()
	{
		lock (_gate)
		{
			_shutdown ??= ShutDownAsync();

			return new ValueTask(_shutdown);
		}
	}

	private SshPoolWaiter Waiter(SshConnectionIdentity identity, bool forChannel)
	{
		SshClient.Check(identity);

		return new SshPoolWaiter(new SshPoolKey(identity, _client.CurrentSettings()), forChannel);
	}

	private async ValueTask<SshPoolEntry> WaitAsync(SshPoolWaiter waiter, bool again, CancellationToken cancellationToken)
	{
		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_shutdown is not null, typeof(ISshConnectionPool));
			cancellationToken.ThrowIfCancellationRequested();

			if (again)
			{
				// It came before those that wait now.
				waiter.Again();
				waiter.Node = _waiting.AddFirst(waiter);
			}
			else
			{
				waiter.Node = _waiting.AddLast(waiter);
			}

			Serve();

			// What is being made is bounded by the connections of the pool, so only the other waiters count.
			if (!again && waiter.Node.List is not null && waiter.Awaits is null
				&& _waiting.Count(static other => other.Awaits is null) > _mostWaiters)
			{
				Fail(waiter, new SshPoolExhaustedException("Too many callers already wait for a connection."));
			}
		}

		using CancellationTokenRegistration registration = cancellationToken.UnsafeRegister(
			(_, token) => Withdraw(waiter, token),
			state: null);

		return await waiter.Granted.Task.ConfigureAwait(false);
	}

	private void Withdraw(SshPoolWaiter waiter, CancellationToken token)
	{
		lock (_gate)
		{
			if (waiter.Node?.List is not null)
			{
				Take(waiter);
				waiter.Granted.TrySetCanceled(token);
				Serve();
				GiveUpUnwantedConnects();
			}
		}
	}

	private SshClientChannel Hold(SshPoolEntry entry, SshClientChannel channel)
	{
		int released = 0;

		void GiveBack()
		{
			if (Interlocked.Exchange(ref released, 1) == 0)
			{
				Release(entry);
			}
		}

		// Disposing gives the place back at once; a channel closed through its stream does when both sides closed it.
		channel.OnDisposed(GiveBack);
		_ = channel.Closed.ContinueWith(_ => GiveBack(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

		return channel;
	}

	private void Release(SshPoolEntry entry)
	{
		lock (_gate)
		{
			if (!entry.Retired)
			{
				GiveBack(entry);
				Serve();
			}
		}
	}

	private bool NoteShortage(SshPoolEntry entry, SshPoolWaiter waiter, SshChannelOpenException refusal)
	{
		lock (_gate)
		{
			if (entry.Retired)
			{
				return true;
			}

			int others = entry.Places - 1;

			if (others > 0)
			{
				entry.ChannelPlaces = Math.Min(entry.ChannelPlaces, others);
				waiter.Excluded.Add(entry);
				waiter.Refusal = refusal;
			}

			GiveBack(entry);
			Serve();

			return others > 0;
		}
	}

	private void Discard(SshPoolEntry entry)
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

	private void GiveBack(SshPoolEntry entry)
	{
		entry.Places--;
		entry.LastUsed = _clock.GetUtcNow();

		if (entry.Places == 0)
		{
			// The server may have had no room for a while only, so what it refused is tried again from here on.
			entry.ChannelPlaces = int.MaxValue;
			entry.IdleSince = _clock.GetTimestamp();
			ArmIdle(entry);
		}
	}

	private Task ShutDownAsync()
	{
		while (_waiting.First is { } first)
		{
			Fail(first.Value, new ObjectDisposedException(nameof(ISshConnectionPool)));
		}

		_ = _stopping.CancelAsync();

		foreach (SshPoolEntry entry in _entries.ToArray())
		{
			Retire(entry);
		}

		return WaitForAsync(Task.WhenAll(_running));
	}

	private async Task WaitForAsync(Task running)
	{
		try
		{
			await running.WaitAsync(_shutdownTimeout, _clock).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// What did not end in time goes on ending by itself.
		}
	}

	private sealed class Lease(SshConnectionPool pool, SshPoolEntry entry) : ISshConnectionLease
	{
		private int _returned;

		public ISshConnection Connection
		{
			get
			{
				ObjectDisposedException.ThrowIf(Volatile.Read(ref _returned) != 0, typeof(ISshConnectionLease));

				return entry.Connection!;
			}
		}

		public ValueTask DisposeAsync()
		{
			if (Interlocked.Exchange(ref _returned, 1) == 0)
			{
				pool.Release(entry);
			}

			return ValueTask.CompletedTask;
		}
	}

	private sealed class ReuseAll : ISshPoolPolicy
	{
		public bool CanReuse(SshPooledConnectionInfo connection) => true;
	}
}
