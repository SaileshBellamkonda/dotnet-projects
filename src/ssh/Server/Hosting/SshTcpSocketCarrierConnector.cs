// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Opens a TCP connection as a socket carrier, for a server that connects to its client.</summary>
/// <remarks>
/// <para>
/// A separated server hands only sockets to its network process. A call home caller of such a server uses this connector
/// and <see cref="ISshCarrierServer.ServeAsync"/>.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public sealed class SshTcpSocketCarrierConnector : ISshCarrierConnector
{
	private const string LAYER_NAME = "tcp";

	/// <inheritdoc/>
	/// <remarks>Takes a <see cref="DnsEndPoint"/> or an <see cref="IPEndPoint"/>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="target"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshCarrierException">
	/// Thrown when the target is of another kind, or no TCP connection to it can be made.
	/// </exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the carrier owns it.")]
	public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		if (target is not (DnsEndPoint or IPEndPoint))
		{
			throw new SshCarrierException("TCP reaches a host name or an address only.") { Layer = LAYER_NAME };
		}

		// Without a family the socket takes both, which a name may need.
		Socket socket = target is IPEndPoint address
			? new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
			: new Socket(SocketType.Stream, ProtocolType.Tcp);

		try
		{
			await OpenAsync(socket, target, cancellationToken).ConfigureAwait(false);

			return new SshTcpServerListener.SshTcpCarrier(socket);
		}
		catch (SocketException exception)
		{
			socket.Dispose();

			throw new SshCarrierException("The TCP connection could not be opened.", exception) { Layer = LAYER_NAME };
		}
		catch
		{
			socket.Dispose();

			throw;
		}
	}

	// On Windows an asynchronous connect ties the socket to the completion port of this process, and the network process of a
	// separated server could then not use the socket it is handed. A blocking connect leaves it free.
	private static async ValueTask OpenAsync(Socket socket, EndPoint target, CancellationToken cancellationToken)
	{
		if (!OperatingSystem.IsWindows())
		{
			await socket.ConnectAsync(target, cancellationToken).ConfigureAwait(false);

			return;
		}

		// Closing the socket ends the connect.
		CancellationTokenRegistration cancelled = cancellationToken.Register(static state => ((Socket)state!).Dispose(), socket);
		await using (cancelled.ConfigureAwait(false))
		{
			try
			{
				await Task.Run(() => socket.Connect(target), cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is SocketException or ObjectDisposedException && cancellationToken.IsCancellationRequested)
			{
				throw new OperationCanceledException(cancellationToken);
			}
		}
	}
}
