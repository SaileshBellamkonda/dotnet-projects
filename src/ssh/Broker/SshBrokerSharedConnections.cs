// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Broker;

/// <summary>One connection that clients share. Its members change under the lock of the list that holds it.</summary>
internal sealed class SshBrokerSharedConnection(SshBrokerTarget target, byte[]? credentials)
{
	public SshBrokerTarget Target => target;

	/// <summary>Gets what tells the credentials that open the connection, or <see langword="null"/> when nothing can.</summary>
	public byte[]? Credentials => credentials;

	/// <summary>Gets or sets the number of requests that were given the connection and have not taken or left it.</summary>
	public int Claims { get; set; }

	public uint Number { get; set; }

	public ISshConnection? Connection { get; set; }

	/// <summary>Gets or sets what the host keys of the connection are looked up with before it is used again.</summary>
	public SshBrokerHostKeys? HostKeys { get; set; }

	/// <summary>Gets the attempt, which gives 0 or the code of FAILED.</summary>
	public Task<uint> Connecting { get; set; } = Task.FromResult(0u);

	[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "It has no timer and no wait handle to release.")]
	public CancellationTokenSource Cancel { get; } = new();

	public ITimer? Idle { get; set; }

	public int Waiters { get; set; }

	public int Channels { get; set; }

	public bool Ended { get; set; }

	public HashSet<SshBrokerSession> Holders { get; } = [];
}

/// <summary>
/// The connections the broker holds: made once, kept while they have channels and then for the idle time.
/// </summary>
/// <remarks>
/// <para>
/// A target has at most one connection that is given to further requests, and only to those whose credentials are the ones
/// that opened it. One that is no longer given stays with the clients that have it and ends when the last has left.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshBrokerSharedConnections(ISshClient client, TimeSpan idleTimeout, TimeProvider clock) : IAsyncDisposable
{
	private readonly Lock _gate = new();
	private readonly Dictionary<SshBrokerTarget, SshBrokerSharedConnection> _byTarget = [];
	private readonly Dictionary<uint, SshBrokerSharedConnection> _byNumber = [];

	// Every connection that has not ended, also one that no further request is given.
	private readonly HashSet<SshBrokerSharedConnection> _live = [];
	private readonly List<Task> _closing = [];
	private uint _last;
	private bool _disposed;

	/// <summary>
	/// Gives the connection of a target that was opened with the credentials of <paramref name="identity"/>, making one
	/// when there is none.
	/// </summary>
	/// <returns>
	/// The connection and 0, or no connection and the code of FAILED. A connection that is given is settled with
	/// <see cref="Settle"/> once the client has it or will not.
	/// </returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a lookup fails with, nothing is given.")]
	public async ValueTask<(SshBrokerSharedConnection? Shared, uint Failure)> JoinAsync(
		SshBrokerTarget target,
		SshConnectionIdentity identity,
		CancellationToken cancellationToken)
	{
		ISshHostKeyVerifier verifier = identity.HostTrust!.Verifier;
		byte[]? credentials = SshBrokerCredentials.Of(identity);

		// A connection that turns out to be unusable is ended, so the next turn makes another one.
		while (true)
		{
			SshBrokerSharedConnection? shared;
			bool kept;

			lock (_gate)
			{
				if (_disposed)
				{
					return (null, SshBrokerProtocol.OTHER_FAILURE);
				}

				_ = _byTarget.TryGetValue(target, out shared);

				if (shared is not null && !SshBrokerCredentials.Same(shared.Credentials, credentials))
				{
					_byTarget.Remove(target);
					EndIfUnused(shared);
					shared = null;
				}

				if (shared is null)
				{
					if (_live.Count >= SshBrokerProtocol.MAXIMUM_CONNECTIONS)
					{
						return (null, SshBrokerProtocol.TOO_MANY_CONNECTIONS);
					}

					shared = new SshBrokerSharedConnection(target, credentials) { HostKeys = new SshBrokerHostKeys(verifier) };
					_live.Add(shared);

					if (credentials is not null)
					{
						_byTarget[target] = shared;
					}

					SshBrokerSharedConnection made = shared;
					SshConnectionIdentity watched = identity with { HostTrust = new SshHostTrust { Verifier = made.HostKeys } };
					shared.Connecting = Task.Run(() => ConnectAsync(made, watched));
				}

				kept = shared.Connection is not null;
				shared.Waiters++;
				shared.Claims++;
			}

			bool given = false;

			try
			{
				uint failure;

				try
				{
					failure = await shared.Connecting.WaitAsync(cancellationToken).ConfigureAwait(false);
				}
				finally
				{
					lock (_gate)
					{
						// Nobody waits for the attempt any more. The next request for the target makes one of its own.
						if (--shared.Waiters == 0 && shared.Connection is null && !shared.Ended)
						{
							Forget(shared);
							_ = shared.Cancel.CancelAsync();
						}
					}
				}

				if (failure != 0)
				{
					return (null, failure);
				}

				shared.HostKeys!.Latest = verifier;

				try
				{
					// The key of a connection that was waited for was verified a moment ago.
					given = !kept || await IsStillTrustedAsync(shared, cancellationToken).ConfigureAwait(false);
				}
				catch (Exception)
				{
					cancellationToken.ThrowIfCancellationRequested();

					return (null, SshBrokerProtocol.OTHER_FAILURE);
				}

				if (given)
				{
					return (shared, 0);
				}
			}
			finally
			{
				if (!given)
				{
					Settle(shared);
				}
			}
		}
	}

	/// <summary>Ends the claim of a request on a connection it was given.</summary>
	public void Settle(SshBrokerSharedConnection shared)
	{
		lock (_gate)
		{
			shared.Claims--;
			EndIfUnused(shared);
		}
	}

	// A connection that no further request is given ends as soon as nobody has it. The caller holds the lock.
	private void EndIfUnused(SshBrokerSharedConnection shared)
	{
		bool offered = _byTarget.TryGetValue(shared.Target, out SshBrokerSharedConnection? current) && current == shared;

		if (!offered && !shared.Ended && shared.Claims == 0 && shared.Channels == 0 && shared.Holders.Count == 0)
		{
			End(shared, SshDisconnectReason.ByApplication);
		}
	}

	/// <summary>
	/// Looks the host keys of a connection up again before it is used again, and ends it when one is revoked or rejected
	/// by now.
	/// </summary>
	/// <returns><see langword="false"/> when the connection has ended.</returns>
	/// <remarks>A lookup that fails or does not end in time throws, so that nothing is given.</remarks>
	public async ValueTask<bool> IsStillTrustedAsync(SshBrokerSharedConnection shared, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = new(SshBrokerProtocol.LookupTime, clock);
		using CancellationTokenSource both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);

		if (await shared.HostKeys!.IsRefusedNowAsync(both.Token).AsTask().WaitAsync(both.Token).ConfigureAwait(false))
		{
			End(shared, SshDisconnectReason.HostKeyNotVerifiable, keyRefused: true);
		}

		lock (_gate)
		{
			return !shared.Ended;
		}
	}

	/// <summary>
	/// Runs <paramref name="action"/> while the connection lasts, so that what it queues comes before the end of the
	/// connection is told.
	/// </summary>
	public bool WhileOpen(SshBrokerSharedConnection shared, Action action)
	{
		lock (_gate)
		{
			if (shared.Ended)
			{
				return false;
			}

			action();

			return true;
		}
	}

	/// <summary>Counts one channel more for a connection, or says why it cannot have one.</summary>
	public SshBrokerSharedConnection? Reserve(uint number, out uint failure)
	{
		lock (_gate)
		{
			if (!_byNumber.TryGetValue(number, out SshBrokerSharedConnection? shared))
			{
				failure = (uint)SshChannelOpenFailureReason.ConnectFailed;

				return null;
			}

			if (shared.Channels >= SshBrokerProtocol.MAXIMUM_CONNECTION_CHANNELS)
			{
				failure = (uint)SshChannelOpenFailureReason.ResourceShortage;

				return null;
			}

			shared.Channels++;
			shared.Idle?.Dispose();
			shared.Idle = null;
			failure = 0;

			return shared;
		}
	}

	public void Release(SshBrokerSharedConnection shared)
	{
		lock (_gate)
		{
			if (--shared.Channels == 0 && !shared.Ended)
			{
				StartIdle(shared);
				EndIfUnused(shared);
			}
		}
	}

	public async ValueTask DisposeAsync()
	{
		SshBrokerSharedConnection[] all;

		lock (_gate)
		{
			_disposed = true;
			all = [.. _live];
		}

		foreach (SshBrokerSharedConnection shared in all)
		{
			await shared.Cancel.CancelAsync().ConfigureAwait(false);
			await shared.Connecting.ConfigureAwait(false);
			End(shared, SshDisconnectReason.ByApplication);
		}

		Task[] closing;

		lock (_gate)
		{
			closing = [.. _closing];
		}

		await Task.WhenAll(closing).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the attempt fails with, the clients are told a code.")]
	private async Task<uint> ConnectAsync(SshBrokerSharedConnection shared, SshConnectionIdentity identity)
	{
		ISshConnection connection;

		try
		{
			connection = await client.ConnectAsync(identity, shared.Cancel.Token).ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			lock (_gate)
			{
				Forget(shared);
			}

			return failure switch
			{
				SshClientMiddlewareRefusedException => SshBrokerProtocol.TARGET_REFUSED,
				SshHostKeyException => SshBrokerProtocol.HOST_KEY_REFUSED,
				SshAuthenticationException => SshBrokerProtocol.AUTHENTICATION_FAILED,
				SshCarrierException or SshDisconnectedException => SshBrokerProtocol.NOT_REACHED,
				_ => SshBrokerProtocol.OTHER_FAILURE,
			};
		}

		bool given;

		lock (_gate)
		{
			given = !shared.Ended;
		}

		if (!given)
		{
			await connection.DisposeAsync().ConfigureAwait(false);

			return SshBrokerProtocol.NOT_REACHED;
		}

		lock (_gate)
		{
			shared.Connection = connection;
			shared.Number = ++_last;
			_byNumber[shared.Number] = shared;

			// The time runs for a connection on which no channel is ever opened, too.
			StartIdle(shared);
		}

		_ = WatchAsync(shared, connection);

		return 0;
	}

	// The caller holds the lock, so the timer is kept before it can be answered.
	private void StartIdle(SshBrokerSharedConnection shared)
	{
		ITimer? timer = null;
		timer = clock.CreateTimer(
			_ =>
			{
				lock (_gate)
				{
					// One that was stopped meanwhile says nothing.
					if (shared.Channels == 0 && shared.Idle == timer)
					{
						End(shared, SshDisconnectReason.ByApplication);
					}
				}
			},
			state: null,
			idleTimeout,
			Timeout.InfiniteTimeSpan);
		shared.Idle = timer;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The reason is for the clients; without one they are told none.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	private async Task WatchAsync(SshBrokerSharedConnection shared, ISshConnection connection)
	{
		await connection.Closed.ConfigureAwait(false);
		SshDisconnectReason reason = default;

		try
		{
			// Why a connection ended is said by what is asked of it afterwards.
			await connection.RequestKeyExchangeAsync().ConfigureAwait(false);
		}
		catch (SshDisconnectedException ended)
		{
			reason = ended.Disconnect?.Reason ?? default;
		}
		catch (Exception)
		{
			// It ended without a reason to give.
		}

		End(shared, reason);
	}

	// The caller holds the lock.
	private void Forget(SshBrokerSharedConnection shared)
	{
		if (shared.Ended)
		{
			return;
		}

		shared.Ended = true;
		shared.Idle?.Dispose();
		shared.Idle = null;
		_live.Remove(shared);

		// The target may have another connection by now.
		if (_byTarget.TryGetValue(shared.Target, out SshBrokerSharedConnection? current) && current == shared)
		{
			_byTarget.Remove(shared.Target);
		}

		_byNumber.Remove(shared.Number);
	}

	private void End(SshBrokerSharedConnection shared, SshDisconnectReason reason, bool keyRefused = false)
	{
		lock (_gate)
		{
			if (shared.Ended)
			{
				return;
			}

			Forget(shared);

			foreach (SshBrokerSession holder in shared.Holders)
			{
				holder.Ended(shared, reason);
			}

			shared.Holders.Clear();

			if (shared.Connection is ISshConnection connection)
			{
				_closing.RemoveAll(static task => task.IsCompleted);
				_closing.Add(Task.Run(() => CloseAsync(connection, keyRefused)));
			}
		}
	}

	// The server is told why when this side no longer trusts its key.
	private static async Task CloseAsync(ISshConnection connection, bool keyRefused)
	{
		if (keyRefused)
		{
			await connection.DisconnectAsync(SshDisconnectReason.HostKeyNotVerifiable).ConfigureAwait(false);
		}

		await connection.DisposeAsync().ConfigureAwait(false);
	}

	/// <summary>Stops telling a session that is gone.</summary>
	public void Leave(SshBrokerSession session)
	{
		lock (_gate)
		{
			foreach (SshBrokerSharedConnection shared in _live.ToArray())
			{
				if (shared.Holders.Remove(session))
				{
					EndIfUnused(shared);
				}
			}
		}
	}
}
