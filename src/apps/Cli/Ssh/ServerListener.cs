// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>Listens on several addresses and tells which ports they got, which the built-in listener does not.</summary>
/// <param name="addresses">The addresses.</param>
/// <param name="port">The port; 0 takes a free one for each address.</param>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "An accept under way reads the token; the source has no timer and no wait handle.")]
internal sealed class ServerListener(IReadOnlyList<IPAddress> addresses, int port) : ISshServerListenerFactory, ISshServerListener
{
	private readonly List<Socket> _sockets = [];
	private readonly CancellationTokenSource _disposed = new();

	// The accept of each socket that is under way, which outlives the call that started it.
	private Task<Socket>?[] _accepting = [];

	/// <summary>Gets what is listened on.</summary>
	public IReadOnlyList<EndPoint> EndPoints { get; private set; } = [];

	/// <inheritdoc/>
	public EndPoint? LocalEndPoint => EndPoints is [EndPoint only] ? only : null;

	/// <inheritdoc/>
	/// <exception cref="IOException">Thrown when an address cannot be listened on.</exception>
	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
	{
		foreach (IPAddress address in addresses)
		{
			Socket socket = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
			_sockets.Add(socket);

			try
			{
				socket.Bind(new IPEndPoint(address, port));
				socket.Listen();
			}
			catch (SocketException exception)
			{
				_sockets.ForEach(static made => made.Dispose());

				throw new IOException($"Nothing can listen on {new IPEndPoint(address, port)}: {exception.Message}", exception);
			}
		}

		_accepting = new Task<Socket>?[_sockets.Count];
		EndPoints = [.. _sockets.Select(static socket => socket.LocalEndPoint!)];

		return ValueTask.FromResult<ISshServerListener>(this);
	}

	/// <inheritdoc/>
	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);

		for (int i = 0; i < _sockets.Count; i++)
		{
			_accepting[i] ??= _sockets[i].AcceptAsync(_disposed.Token).AsTask();
		}

		Task<Socket> done = await Task.WhenAny(_accepting.Select(static accept => accept!)).WaitAsync(cancellationToken).ConfigureAwait(false);
		_accepting[Array.IndexOf(_accepting, done)] = null;
		Socket accepted = await done.ConfigureAwait(false);

		return new Carrier(accepted);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_disposed.IsCancellationRequested)
		{
			return;
		}

		await _disposed.CancelAsync().ConfigureAwait(false);
		_sockets.ForEach(static socket => socket.Dispose());

		foreach (Task<Socket>? accept in _accepting)
		{
			if (accept is null)
			{
				continue;
			}

			// What ends with the listener is observed, and what was accepted meanwhile is closed.
			await ((Task)accept).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

			if (accept.IsCompletedSuccessfully)
			{
				(await accept.ConfigureAwait(false)).Dispose();
			}
		}
	}

	// A server with accounts hands the socket to the network process of the connection.
	private sealed class Carrier : ISshSocketCarrier
	{
		private readonly Socket _socket;
		private readonly NetworkStream _stream;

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

		public Socket Socket => _socket;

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
