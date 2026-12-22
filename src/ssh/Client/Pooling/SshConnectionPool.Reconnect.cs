// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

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
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nobody to tell.")]
	private async Task RestoreAsync(SshPoolRestore restore)
	{
		try
		{
			Exception error = new SshDisconnectedException("The connection was lost.") { DisconnectReason = SshDisconnectReason.ConnectionLost };

			for (int number = 1; _reconnect.MaximumAttempts is not int most || number <= most; number++)
			{
				SshReconnectAttempt attempt = new() { Identity = restore.Key.Identity, Number = number, Error = error };

				if (_reconnectPolicy.GetDelay(attempt) is not TimeSpan delay)
				{
					return;
				}

				await Task.Delay(delay, _clock, _stopping.Token).ConfigureAwait(false);
				await _attempts.WaitAsync(_stopping.Token).ConfigureAwait(false);

				try
				{
					if (!TryAttempt(restore, out Task<Exception?> connecting))
					{
						return;
					}

					Exception? failure = await connecting.ConfigureAwait(false);

					// Trying again would not change a refused key or login, and can lock an account.
					if (failure is null or SshHostKeyException or SshAuthenticationException)
					{
						return;
					}

					error = failure;
				}
				finally
				{
					_attempts.Release();
				}
			}
		}
		catch (Exception)
		{
			// The pool is closing, or the policy of the application failed.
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
