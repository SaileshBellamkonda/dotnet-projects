// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Connection;

/// <summary>A key exchange with a server that is known by its key, waiting to authenticate.</summary>
/// <remarks>Specification: RFC 4252 section 5.</remarks>
/// <param name="client">The client that ran the key exchange.</param>
/// <param name="server">The entry that was found.</param>
/// <param name="exchange">The transport and what the connect carries with it.</param>
internal sealed class SshServerHandshake(SshClient client, SshConnectionIdentity server, SshClientExchange exchange) : ISshServerHandshake
{
	private int _authenticating;
	private bool _returned;
	private bool _disposed;

	public SshConnectionIdentity Server => server;

	public async ValueTask<ISshConnection> AuthenticateAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		if (Interlocked.Exchange(ref _authenticating, 1) != 0)
		{
			throw new InvalidOperationException("The handshake authenticates once.");
		}

		ISshConnection connection = await client.AuthenticateAsync(server, exchange, cancellationToken).ConfigureAwait(false);
		_returned = true;

		return connection;
	}

	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		// A connection that was returned is its receiver's.
		if (!_returned)
		{
			exchange.Span?.Dispose();
			await exchange.Transport.DisposeAsync().ConfigureAwait(false);
		}
	}
}
