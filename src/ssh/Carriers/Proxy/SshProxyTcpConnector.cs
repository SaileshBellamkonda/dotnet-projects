// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>What reaches the proxy when no other connector is given: a TCP connection.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshProxyTcpConnector : ISshCarrierConnector
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the carrier owns it.")]
	public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		TcpClient client = target is IPEndPoint address ? new TcpClient(address.AddressFamily) : new TcpClient();

		try
		{
			if (target is DnsEndPoint name)
			{
				await client.ConnectAsync(name.Host, name.Port, cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await client.ConnectAsync((IPEndPoint)target, cancellationToken).ConfigureAwait(false);
			}

			// Keystrokes and small requests go out at once.
			client.NoDelay = true;

			return new Carrier(client);
		}
		catch
		{
			client.Dispose();

			throw;
		}
	}

	// The stream of a socket fails with IOException and, once disposed, with ObjectDisposedException, as a carrier's does.
	private sealed class Carrier(TcpClient client) : ISshCarrier
	{
		private readonly NetworkStream _stream = client.GetStream();

		public Stream Stream => _stream;

		public EndPoint? RemoteEndPoint { get; } = client.Client.RemoteEndPoint;

		public EndPoint? LocalEndPoint { get; } = client.Client.LocalEndPoint;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();

			try
			{
				client.Client.Shutdown(SocketShutdown.Send);
			}
			catch (SocketException exception)
			{
				throw new IOException("The connection to the proxy was lost.", exception);
			}

			return ValueTask.CompletedTask;
		}

		public async ValueTask DisposeAsync()
		{
			await _stream.DisposeAsync().ConfigureAwait(false);
			client.Dispose();
		}
	}
}
