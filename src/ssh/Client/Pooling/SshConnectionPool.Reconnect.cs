// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Connection;

namespace GoldBull.Ssh.Client.Pooling;

// Making lost connections again. A connection is made as any other: the host key is judged and the user authenticated
// from the start, and nothing that ran over the lost one is run again. A host key nothing knows is taken only when it is
// the lost connection's: a policy that accepts unknown keys and keeps none would otherwise take any.
// Specification: none (GoldBull design).
internal sealed partial class SshConnectionPool
{
	// The caller holds the lock.
	private void Lose(SshPoolEntry entry)
	{
		// One that was in use counts from now; one that was not keeps the time it has been unused for.
		long unusedSince = entry.Places > 0 ? _clock.GetTimestamp() : entry.IdleSince;
		SshPublicKey? lost = (entry.Connection as SshClientConnection)?.HostKey;
		Retire(entry);

		if (!_reconnect.Enabled || _shutdown is not null)
		{
			return;
		}

		// Connects under way are held to the key too.
		foreach (SshPoolEntry making in _entries.Where(other => other.Connection is null && other.Key.SameIdentity(entry.Key)))
		{
			Pin(making.Pinned, lost);
		}

		SshPoolRestore? earlier = RestoreOf(entry.Key);

		if (earlier is { KeepsKeys: false })
		{
			Pin(earlier.HostKeys, lost);

			return;
		}

		SshPoolRestore restore = new(entry.Key, unusedSince);
		restore.HostKeys.AddRange(earlier?.HostKeys ?? []);
		Pin(restore.HostKeys, lost);

		if (earlier is not null)
		{
			_restores.Remove(earlier);
		}

		_restores.Add(restore);
		// Nobody asked for it, so neither it nor its connects see the ambient values of whoever met the loss.
		Track(StartIn(context: null, () => Task.Run(() => RestoreAsync(restore))));
	}

	private static void Pin(List<SshPublicKey> keys, SshPublicKey? key)
	{
		if (key is not null && !keys.Any(known => known.Blob.Span.SequenceEqual(key.Blob.Span)))
		{
			keys.Add(key);
		}
	}

	// The caller holds the lock.
	private SshPoolRestore? RestoreOf(SshPoolKey key) => _restores.FirstOrDefault(restore => restore.Key.SameIdentity(key));

	// The caller holds the lock. A refused key does not lift the pin: the connects that follow are held to it too.
	private void KeepKeys(SshPoolEntry entry)
	{
		SshPoolRestore? restore = RestoreOf(entry.Key);

		if (restore is null)
		{
			restore = new SshPoolRestore(entry.Key, _clock.GetTimestamp());
			restore.HostKeys.AddRange(entry.Pinned);
			_restores.Add(restore);
		}

		restore.KeepsKeys = true;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A policy that fails ends the attempts; a rent still makes its own.")]
	private async Task RestoreAsync(SshPoolRestore restore)
	{
		try
		{
			Exception error = new SshDisconnectedException("The connection was lost.") { DisconnectReason = SshDisconnectReason.ConnectionLost };

			int number;

			for (number = 1; _reconnect.MaximumAttempts is not int most || number <= most; number++)
			{
				SshReconnectAttempt attempt = new() { Identity = restore.Key.Identity, Number = number, Error = error };

				if (_reconnectPolicy.GetDelay(attempt) is not TimeSpan delay)
				{
					break;
				}

				if (delay < _leastDelay && delay != Timeout.InfiniteTimeSpan)
				{
					delay = _leastDelay;
				}

				await Task.Delay(delay, _clock, _stopping.Token).ConfigureAwait(false);
				await _attempts.WaitAsync(_stopping.Token).ConfigureAwait(false);

				try
				{
					if (!TryAttempt(restore, out Task<Exception?> connecting))
					{
						return;
					}

					SshClientLog.Reconnecting(_client.Logger, number);
					Exception? failure = await connecting.ConfigureAwait(false);
					SshClientTelemetry.CountReconnect(failure);

					if (failure is null)
					{
						return;
					}

					// Trying again would not change a refused key or login, and can lock an account. A refusal of the client's own
					// middleware is final.
					if (failure is SshHostKeyException or SshAuthenticationException or SshClientMiddlewareRefusedException)
					{
						SshClientLog.ReconnectRefused(_client.Logger, number, SshClientTelemetry.ErrorType(failure));

						return;
					}

					error = failure;
				}
				finally
				{
					_attempts.Release();
				}
			}

			// A policy that wants no attempt at all has given nothing up.
			if (number > 1)
			{
				SshClientLog.ReconnectGaveUp(_client.Logger, number - 1);
			}
		}
		catch (Exception failure)
		{
			// A pool that is closing ends the waits, which is nothing to report.
			if (!_stopping.IsCancellationRequested)
			{
				SshClientLog.ReconnectFailed(_client.Logger, SshClientTelemetry.ErrorType(failure));
			}
		}
		finally
		{
			lock (_gate)
			{
				if (!restore.KeepsKeys)
				{
					_restores.Remove(restore);
				}
			}
		}
	}

	// Starts one connect, or nothing when the connection is no longer wanted. It never takes the place of another one.
	private bool TryAttempt(SshPoolRestore restore, out Task<Exception?> connecting)
	{
		lock (_gate)
		{
			if (_shutdown is not null
				|| _entries.Any(entry => entry.Key.SameIdentity(restore.Key))
				|| _entries.Count >= _mostConnections
				|| (_idleTimeout != Timeout.InfiniteTimeSpan && _clock.GetElapsedTime(restore.UnusedSince) >= _idleTimeout))
			{
				connecting = Task.FromResult<Exception?>(null);

				return false;
			}

			// The settings of now, as for any new connection.
			SshPoolEntry entry = Add(restore.Key with { Settings = _client.CurrentSettings() }, restore);
			connecting = Task.Run(() => ConnectAsync(entry));
			Track(connecting);
			Serve();

			return true;
		}
	}
}
