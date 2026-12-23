// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connection;

namespace GoldBull.Ssh.Client.Pooling;

// Looking the host key up again before a kept connection is used.
// Specification: RFC 4251 section 4.1.
internal sealed partial class SshConnectionPool
{
	// A key can be revoked long after the connection was made. Returns whether the granted connection may be used; when it
	// may not, the place is given up and the caller waits for another one. A lookup that fails hands nothing out.
	private async ValueTask<bool> IsStillTrustedAsync(SshPoolEntry entry, SshPoolWaiter waiter, CancellationToken cancellationToken)
	{
		if (waiter.Verified)
		{
			return true;
		}

		SshClientConnection connection = (SshClientConnection)entry.Connection!;
		bool refused;

		try
		{
			refused = await LookUpAsync(connection, entry.Key.Settings.Limits.HandshakeTimeout, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			Release(entry);

			throw;
		}

		lock (_gate)
		{
			// Another caller's lookup, or a loss, can have ended it in the meantime.
			if (entry.Retired)
			{
				return false;
			}

			if (!refused)
			{
				return true;
			}

			SshClientLog.KeptKeyRefused(_client.Logger);
			Retire(entry, keyRefused: true);
			Serve();

			return false;
		}
	}

	// The lookup gets the time of a handshake, within which the same verifier answered when the connection was made.
	private async ValueTask<bool> LookUpAsync(SshClientConnection connection, TimeSpan time, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = new(time, _clock);
		using CancellationTokenSource both = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);

		try
		{
			// The wait ends by itself, so that a verifier that does not look at the token holds nobody.
			return await connection.IsHostKeyRefusedAsync(both.Token).AsTask().WaitAsync(both.Token).ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			cancellationToken.ThrowIfCancellationRequested();

			throw new SshException(
				"The host key could not be verified.",
				limit.IsCancellationRequested ? new TimeoutException("The lookup did not end in time.", failure) : failure)
			{
				DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable,
			};
		}
	}
}
