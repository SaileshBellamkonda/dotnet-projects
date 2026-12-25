// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// Takes the TCP connections of servers that call home.
/// </summary>
/// <remarks>
/// <para>
/// The ports that are registered for call home belong to other protocols, so there is no default port.
/// </para>
/// <para>
/// Specification: RFC 8071 section 3.1.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A call that is still under way reads its token; it has no timer and no wait handle.")]
public sealed class SshCallHomeTcpCarrierListener : ISshCallHomeCarrierListener
{
	private readonly CancellationTokenSource _disposed = new();
	private readonly Socket _socket;

	/// <summary>Initializes a new instance of the <see cref="SshCallHomeTcpCarrierListener"/> class and starts listening.</summary>
	/// <param name="address">The address and port to listen on; port 0 takes a free port.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="address"/> is <see langword="null"/>.</exception>
	/// <exception cref="SocketException">Thrown when the address cannot be listened on.</exception>
	public SshCallHomeTcpCarrierListener(IPEndPoint address)
	{
		ArgumentNullException.ThrowIfNull(address);
		_socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);

		try
		{
			_socket.Bind(address);
			_socket.Listen();
		}
		catch
		{
			_socket.Dispose();

			throw;
		}
	}

	/// <inheritdoc/>
	public EndPoint? LocalEndPoint => _disposed.IsCancellationRequested ? null : _socket.LocalEndPoint;

	/// <inheritdoc/>
	/// <remarks>Cancelling an accept leaves the listener as it was.</remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the carrier.")]
	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposed.Token);

		try
		{
			return new Carrier(await _socket.AcceptAsync(either.Token).ConfigureAwait(false));
		}
		catch (Exception exception) when (_disposed.IsCancellationRequested
			&& exception is OperationCanceledException or SocketException or ObjectDisposedException)
		{
			throw new ObjectDisposedException(nameof(SshCallHomeTcpCarrierListener), exception);
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_disposed.IsCancellationRequested)
		{
			return;
		}

		await _disposed.CancelAsync().ConfigureAwait(false);
		_socket.Dispose();
	}

	private sealed class Carrier : ISshCarrier
	{
		private readonly Socket _socket;
		private readonly NetworkStream _stream;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier disposes the stream, which owns the socket.")]
		public Carrier(Socket socket)
		{
			try
			{
				socket.NoDelay = true;
				RemoteEndPoint = socket.RemoteEndPoint;
				LocalEndPoint = socket.LocalEndPoint;
				_socket = socket;
				_stream = new NetworkStream(socket, ownsSocket: true);
			}
			catch
			{
				socket.Dispose();

				throw;
			}
		}

		public Stream Stream => _stream;

		public EndPoint? RemoteEndPoint { get; }

		public EndPoint? LocalEndPoint { get; }

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			_socket.Shutdown(SocketShutdown.Send);

			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync() => _stream.DisposeAsync();
	}
}
