// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.WebSockets;

using RawSocket = System.Net.WebSockets.WebSocket;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <summary>
/// SSH over an open WebSocket.
/// </summary>
/// <remarks>
/// <para>
/// The SSH bytes travel in binary messages whose boundaries and fragments carry no meaning. A close frame ends the
/// stream and is answered at once. A text message, or a message longer than <see cref="MAXIMUM_MESSAGE_LENGTH"/>, closes
/// the carrier and fails the read with an <see cref="IOException"/>. A lost connection is an
/// <see cref="SshDisconnectedException"/>.
/// </para>
/// <para>
/// A WebSocket cannot end one direction on its own, so <see cref="CompleteWritesAsync"/> does nothing; each write is sent
/// as it is made. Cancelling a read leaves the socket usable; cancelling a write ends the connection. Disposing the
/// carrier asynchronously closes the WebSocket and waits briefly for the answer; a synchronous disposal of its stream
/// drops it.
/// </para>
/// <para>
/// A server wraps the socket that its host accepted, after asking <see cref="AcceptsUpgrade"/> about the request. A
/// client uses <see cref="SshWebSocketCarrierConnector"/>.
/// </para>
/// <para>
/// Specification: RFC 6455 sections 4.2.2, 5.4, 5.5.1, 5.6, 7.1.2, 7.4.1 and 10.2. The subprotocol name and how SSH maps
/// onto messages are GoldBull design.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The semaphore has no wait handle, and a write still running has to release it.")]
public sealed class SshWebSocketCarrier : ISshCarrier
{
	/// <summary>The WebSocket subprotocol of SSH. The domain in it is a placeholder until the project chooses one.</summary>
	public const string SUB_PROTOCOL = "ssh.placeholder.invalid";

	/// <summary>The longest message a carrier takes, all its fragments together.</summary>
	public const int MAXIMUM_MESSAGE_LENGTH = 1024 * 1024;

	private const int SENT_MESSAGE_LENGTH = 32 * 1024;
	private const int RECEIVE_BUFFER_LENGTH = 16 * 1024;

	private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(2);

	private readonly RawSocket _socket;
	private readonly IDisposable? _connection;
	private readonly Bytes _stream;
	private readonly byte[] _received = new byte[RECEIVE_BUFFER_LENGTH];

	// One frame goes out at a time, a close frame included.
	private readonly SemaphoreSlim _sending = new(1, 1);
	private Task<ValueWebSocketReceiveResult>? _receiving;
	private string? _violation;
	private int _offset;
	private int _count;
	private int _messageLength;
	private bool _ended;
	private volatile bool _disposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshWebSocketCarrier"/> class.
	/// </summary>
	/// <param name="webSocket">The open socket, which the carrier takes over.</param>
	/// <param name="remoteEndPoint">The address of the peer, when the host knows it.</param>
	/// <param name="localEndPoint">The address of this end, when the host knows it.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="webSocket"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="webSocket"/> does not speak <see cref="SUB_PROTOCOL"/>. The caller keeps the socket.
	/// </exception>
	public SshWebSocketCarrier(RawSocket webSocket, EndPoint? remoteEndPoint = null, EndPoint? localEndPoint = null)
		: this(webSocket, remoteEndPoint, localEndPoint, connection: null)
	{
	}

	/// <summary>Initializes a carrier that also closes what the socket was opened with.</summary>
	internal SshWebSocketCarrier(RawSocket webSocket, EndPoint? remoteEndPoint, EndPoint? localEndPoint, IDisposable? connection)
	{
		ArgumentNullException.ThrowIfNull(webSocket);

		if (webSocket.SubProtocol != SUB_PROTOCOL)
		{
			throw new ArgumentException("The socket does not speak the SSH subprotocol.", nameof(webSocket));
		}

		_socket = webSocket;
		_connection = connection;
		_stream = new Bytes(this);
		RemoteEndPoint = remoteEndPoint;
		LocalEndPoint = localEndPoint;
	}

	/// <inheritdoc/>
	public Stream Stream => _stream;

	/// <inheritdoc/>
	public EndPoint? RemoteEndPoint { get; }

	/// <inheritdoc/>
	public EndPoint? LocalEndPoint { get; }

	/// <summary>Says whether a request to upgrade is one for SSH that a server should take.</summary>
	/// <param name="requestedSubProtocols">
	/// The subprotocols the request asks for. An entry may be a whole header value with a list in it.
	/// </param>
	/// <param name="origin">The <c>Origin</c> header of the request; <see langword="null"/> when it has none.</param>
	/// <param name="allowedOrigins">
	/// The origins whose pages may open the socket, such as <c>https://app.example</c>; <see langword="null"/> allows none.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the request asks for <see cref="SUB_PROTOCOL"/> and either has no <c>Origin</c> or an
	/// allowed one. A browser always sends the header; another client need not, and can send what it likes, so this is no
	/// authentication.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="requestedSubProtocols"/> is <see langword="null"/>.
	/// </exception>
	public static bool AcceptsUpgrade(
		IEnumerable<string> requestedSubProtocols,
		string? origin,
		IEnumerable<string>? allowedOrigins = null)
	{
		ArgumentNullException.ThrowIfNull(requestedSubProtocols);

		bool asked = requestedSubProtocols.Any(
			static value => value.Split(',', StringSplitOptions.TrimEntries).Contains(SUB_PROTOCOL, StringComparer.Ordinal));

		return asked && (origin is null || allowedOrigins?.Contains(origin, StringComparer.OrdinalIgnoreCase) == true);
	}

	/// <inheritdoc/>
	/// <remarks>Every write is sent as it is made, and the socket stays open in both directions.</remarks>
	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		cancellationToken.ThrowIfCancellationRequested();

		return ValueTask.CompletedTask;
	}

	// The stream closes the carrier and does nothing more, so the two end each other once.
	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _stream.DisposeAsync();

	private static SshDisconnectedException Lost(Exception cause) =>
		new("The WebSocket connection was lost.", cause) { DisconnectReason = SshDisconnectReason.ConnectionLost };

	private static bool IsOfAClosingSocket(Exception exception) =>
		exception is OperationCanceledException or WebSocketException or IOException or ObjectDisposedException
			or InvalidOperationException;

	private async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		while (_count == 0)
		{
			if (_violation is not null)
			{
				throw new IOException(_violation);
			}

			if (_ended)
			{
				return 0;
			}

			ValueWebSocketReceiveResult result = await ReceiveAsync(cancellationToken).ConfigureAwait(false);

			if (result.MessageType == WebSocketMessageType.Close)
			{
				_ended = true;
				await CloseOutputAsync(WebSocketCloseStatus.NormalClosure).ConfigureAwait(false);
			}
			else if (result.MessageType == WebSocketMessageType.Text)
			{
				_violation = "The peer sent a text message, which SSH is not carried in.";
				await CloseOutputAsync(WebSocketCloseStatus.InvalidMessageType).ConfigureAwait(false);
			}
			else if (result.Count > MAXIMUM_MESSAGE_LENGTH - _messageLength)
			{
				_violation = "The peer sent a message that is too long.";
				await CloseOutputAsync(WebSocketCloseStatus.MessageTooBig).ConfigureAwait(false);
			}
			else
			{
				_messageLength = result.EndOfMessage ? 0 : _messageLength + result.Count;
				_offset = 0;
				_count = result.Count;
			}
		}

		int count = Math.Min(_count, buffer.Length);
		_received.AsMemory(_offset, count).CopyTo(buffer);
		_offset += count;
		_count -= count;

		return count;
	}

	// The receive outlives a read that is cancelled, since cancelling the socket's own receive would abort the socket.
	private async ValueTask<ValueWebSocketReceiveResult> ReceiveAsync(CancellationToken cancellationToken)
	{
		ValueWebSocketReceiveResult result;

		try
		{
			_receiving ??= _socket.ReceiveAsync(_received.AsMemory(), CancellationToken.None).AsTask();
			result = await _receiving.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			throw Lost(exception);
		}

		_receiving = null;

		// A close that disposal asked for is not an end of the stream.
		ObjectDisposedException.ThrowIf(_disposed, this);

		return result;
	}

	private async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			while (!buffer.IsEmpty)
			{
				int count = Math.Min(buffer.Length, SENT_MESSAGE_LENGTH);
				await _socket
					.SendAsync(buffer[..count], WebSocketMessageType.Binary, endOfMessage: true, cancellationToken)
					.ConfigureAwait(false);
				buffer = buffer[count..];
			}
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			throw Lost(exception);
		}
		finally
		{
			_sending.Release();
		}
	}

	// Says why the socket closes, within a bound: the connection ends whether or not the peer hears it.
	private async ValueTask CloseOutputAsync(WebSocketCloseStatus status)
	{
		using CancellationTokenSource limit = new(CloseTimeout);

		try
		{
			await _sending.WaitAsync(limit.Token).ConfigureAwait(false);

			try
			{
				await _socket.CloseOutputAsync(status, statusDescription: null, limit.Token).ConfigureAwait(false);
			}
			finally
			{
				_sending.Release();
			}
		}
		catch (Exception exception) when (IsOfAClosingSocket(exception))
		{
			// Nothing is left to tell the peer with.
		}
	}

	private async ValueTask CloseAsync()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		if (_violation is null && _socket.State == WebSocketState.Open)
		{
			using CancellationTokenSource limit = new(CloseTimeout);

			try
			{
				await _sending.WaitAsync(limit.Token).ConfigureAwait(false);

				try
				{
					// The closing handshake, so that what was sent is read before the connection goes.
					await _socket
						.CloseAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, limit.Token)
						.ConfigureAwait(false);
				}
				finally
				{
					_sending.Release();
				}
			}
			catch (Exception exception) when (IsOfAClosingSocket(exception))
			{
				// A peer that does not answer in time is dropped.
			}
		}

		Release();
	}

	private void Drop()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		_socket.Abort();
		Release();
	}

	private void Release()
	{
		_socket.Dispose();
		_connection?.Dispose();
	}

	private sealed class Bytes(SshWebSocketCarrier owner) : Stream
	{
		public override bool CanRead => !owner._disposed;

		public override bool CanSeek => false;

		public override bool CanWrite => !owner._disposed;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			owner.ReadAsync(buffer, cancellationToken);

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			owner.WriteAsync(buffer, cancellationToken);

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override int Read(byte[] buffer, int offset, int count) =>
			ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

		public override void Write(byte[] buffer, int offset, int count) =>
			WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

		public override void Flush()
		{
		}

		public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override async ValueTask DisposeAsync()
		{
			await owner.CloseAsync().ConfigureAwait(false);
			await base.DisposeAsync().ConfigureAwait(false);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				owner.Drop();
			}

			base.Dispose(disposing);
		}
	}
}
