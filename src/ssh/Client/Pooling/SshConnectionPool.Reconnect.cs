// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Connection;

namespace GoldBull.Ssh.Client.Pooling;

// Making lost connections again. A connection is made as any other: the host key is judged and the user authenticated
// from the start, and nothing that ran over the lost one is run again.
// Specification: none (GoldBull design).
internal sealed partial class SshConnectionPool
{
	// The caller holds the lock.
	private void Lose(SshPoolEntry entry)
	{
		// One that was in use counts from now; one that was not keeps the time it has been unused for.
		long unusedSince = entry.Places > 0 ? _clock.GetTimestamp() : entry.IdleSince;
		Retire(entry);

		if (_reconnect.Enabled && _shutdown is null && !_restores.Any(restore => restore.Key.SameIdentity(entry.Key)))
		{
			SshPoolRestore restore = new(entry.Key, unusedSince);
			_restores.Add(restore);
			// Nobody asked for it, so neither it nor its connects see the ambient values of whoever met the loss.
			Track(StartIn(context: null, () => Task.Run(() => RestoreAsync(restore))));
		}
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

					// Trying again would not change a refused key or login, and can lock an account.
					if (failure is SshHostKeyException or SshAuthenticationException)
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
				_restores.Remove(restore);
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
			SshPoolEntry entry = new(restore.Key with { Settings = _client.CurrentSettings() }) { Restore = restore };
			_entries.Add(entry);
			connecting = Task.Run(() => ConnectAsync(entry));
			Track(connecting);
			Serve();

			return true;
		}
	}
}
