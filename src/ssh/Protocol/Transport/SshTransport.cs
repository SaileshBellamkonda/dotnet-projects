// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;
using System.Text;
using System.Threading.Channels;

using GoldBull.Ssh.Protocol.Algorithms;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// The transport layer of one connection, client or server: identification, key exchange and re-exchange, packets and
/// the transport messages.
/// </summary>
/// <remarks>
/// <para>
/// The transport reads the carrier on its own, so it answers re-exchanges and transport messages whether or not a caller
/// is receiving. It handles those itself and hands the messages of the layers above to <see cref="ReceiveAsync"/>. While
/// a key exchange runs, sends of those layers wait, up to a bound on the queued data.
/// </para>
/// <para>
/// User authentication is not part of the transport. <c>Ssh.Client</c> and <c>Ssh.Server</c> run it here, with
/// <see cref="RequestServiceAsync"/> or <see cref="AcceptServiceAsync"/>, <see cref="SendAsync"/> and
/// <see cref="ReceiveAsync"/>, and then start an <c>SshConnection</c> with the authenticated user's name.
/// </para>
/// <para>
/// A violation by the peer disconnects with the matching reason; the pending and later calls then throw
/// <see cref="SshDisconnectedException"/>.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 4 to 11; RFC 8308 sections 2 and 3; draft-ietf-sshm-strict-kex-03 section 3.
/// </para>
/// </remarks>
public sealed partial class SshTransport : IAsyncDisposable
{
	private readonly ISshCarrier _carrier;
	private readonly SshTransportOptions _options;
	private readonly ISshRandom _random;
	private readonly PipeReader _input;
	private readonly PipeWriter _output;
	private readonly SshPacketReader _reader;
	private readonly SshPacketWriter _writer;
	private readonly byte[] _ownLine;

	// One packet is written at a time, and the writer, the compressor and the exchange state change only under it.
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A call made after disposal still takes it to learn why the connection ended; its wait handle is never used.")]
	private readonly SemaphoreSlim _sending = new(1, 1);
	private readonly CancellationTokenSource _lifetime = new();
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly Channel<SshMessage> _received = Channel.CreateUnbounded<SshMessage>();

	private byte[] _peerLine = [];
	private byte[]? _ownInit;
	private TaskCompletionSource? _exchange;
	private TaskCompletionSource? _drained;
	private ISshCompressor? _compressor;
	private ISshDecompressor? _decompressor;
	private SshDisconnectedException? _end;
	private Task _reading = Task.CompletedTask;
	private long _queuedBytes;
	private long _waitingBytes;
	private int _disposed;
	private volatile bool _handshakeExpired;

	private SshTransport(ISshCarrier carrier, SshTransportOptions options)
	{
		_carrier = carrier;
		_options = options;
		_random = options.Random ?? new SshSystemRandom();
		_input = PipeReader.Create(carrier.Stream, new StreamPipeReaderOptions(leaveOpen: true));
		_output = PipeWriter.Create(carrier.Stream, new StreamPipeWriterOptions(leaveOpen: true));
		_reader = new SshPacketReader(_input, options.Limits) { RefuseSequenceWrap = true };
		_writer = new SshPacketWriter(_output, _random) { RefuseSequenceWrap = true, TrafficPadding = options.TrafficPadding };
		_ownLine = Encoding.ASCII.GetBytes((options.Identification ?? LibraryIdentification()).ToLine());
	}

	/// <summary>Gets a value indicating whether this side is the server.</summary>
	/// <value><see langword="true"/> for an accepted connection.</value>
	public bool IsServer => _options is SshServerTransportOptions;

	/// <summary>Gets the session identifier: the exchange hash of the first key exchange.</summary>
	/// <value>It stays the same for the connection.</value>
	public ReadOnlyMemory<byte> SessionId { get; private set; }

	/// <summary>Gets what the method of the first key exchange kept, for an authentication method.</summary>
	/// <value>
	/// <see cref="SshKeyExchangeResult.KeyExchangeState"/> of that exchange, which the transport disposes with itself;
	/// <see langword="null"/> when it kept nothing.
	/// </value>
	public IDisposable? KeyExchangeState { get; private set; }

	/// <summary>Gets the algorithms of the latest key exchange.</summary>
	/// <value>They can change with a re-exchange.</value>
	public SshNegotiatedAlgorithms? Algorithms { get; private set; }

	/// <summary>Gets what the keys in use protect, which a method that sends a secret checks first.</summary>
	/// <value>
	/// Confidentiality when the ciphers of both directions encrypt, integrity when every packet of both is
	/// authenticated, and server authentication on a client once its verifier accepted the host key. It can change with a
	/// re-exchange.
	/// </value>
	public SshTransportProtections Protection { get; private set; }

	/// <summary>Gets the peer's identification.</summary>
	/// <value>As the peer sent it.</value>
	public SshIdentification? PeerIdentification { get; private set; }

	/// <summary>Gets the extensions the peer sent.</summary>
	/// <value>Those of its latest EXT_INFO; empty when it sent none.</value>
	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions { get; } = ReadOnlyDictionary<string, ReadOnlyMemory<byte>>.Empty;

	/// <summary>Gets a value indicating whether strict key exchange is in force.</summary>
	/// <value>Fixed by the first key exchange.</value>
	[Experimental("GBSSH002", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/strict-key-exchange.html")]
	public bool IsStrictKeyExchange => _strict;

	/// <summary>Gets the number of bytes held for the layers above and not taken yet, in both directions.</summary>
	/// <value>Zero when everything received was taken and everything queued was sent.</value>
	public long BufferedBytes => Interlocked.Read(ref _queuedBytes) + Interlocked.Read(ref _waitingBytes);

	/// <summary>Gets a task that completes when the connection has ended.</summary>
	/// <value>It never faults; the reason is on the exceptions of the calls.</value>
	public Task Closed => _closed.Task;

	/// <summary>Runs the client side on a carrier: the identification exchange and the first key exchange.</summary>
	/// <param name="carrier">The connected carrier; the transport owns it, also when the call fails.</param>
	/// <param name="options">The options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connected transport.</returns>
	/// <exception cref="ArgumentException">Thrown when the options cannot be used.</exception>
	/// <exception cref="SshDisconnectedException">Thrown when the connection ends first.</exception>
	public static ValueTask<SshTransport> ConnectAsync(ISshCarrier carrier, SshClientTransportOptions options, CancellationToken cancellationToken = default) =>
		StartAsync(carrier, options, cancellationToken);

	/// <summary>Runs the server side on a carrier: the identification exchange and the first key exchange.</summary>
	/// <param name="carrier">The accepted carrier; the transport owns it, also when the call fails.</param>
	/// <param name="options">The options.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connected transport.</returns>
	/// <exception cref="ArgumentException">Thrown when the options cannot be used.</exception>
	/// <exception cref="SshDisconnectedException">Thrown when the connection ends first.</exception>
	public static ValueTask<SshTransport> AcceptAsync(ISshCarrier carrier, SshServerTransportOptions options, CancellationToken cancellationToken = default) =>
		StartAsync(carrier, options, cancellationToken);

	/// <summary>Sends a message of a layer above the transport.</summary>
	/// <param name="message">The message; its body is read before the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the message has been accepted for sending.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	public async ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		if (message.Number is SshMessageNumbers.DISCONNECT or (>= SshMessageNumbers.KEXINIT and <= SshMessageNumbers.KEY_EXCHANGE_METHOD_LAST))
		{
			throw new ArgumentException("The transport sends its own messages for ending and for key exchange.", nameof(message));
		}

		byte[] payload = [message.Number, .. message.Body.Span];
		Interlocked.Add(ref _waitingBytes, payload.Length);

		try
		{
			while (true)
			{
				Task exchange;
				await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);

				try
				{
					ThrowIfEnded();

					if (_exchange is null)
					{
						// Not cancellable by the caller: half a packet would end the connection.
						await WriteAsync(payload).ConfigureAwait(false);

						return;
					}

					exchange = _exchange.Task;
				}
				finally
				{
					_sending.Release();
				}

				await exchange.WaitAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			await EndAsync(exception).ConfigureAwait(false);

			throw Ended();
		}
		finally
		{
			Interlocked.Add(ref _waitingBytes, -payload.Length);
		}
	}

	/// <summary>Waits for the next message of a layer above the transport.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the message; its body stays valid until the next call.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	public async ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default)
	{
		while (true)
		{
			if (_received.Reader.TryRead(out SshMessage message))
			{
				Interlocked.Add(ref _queuedBytes, -(message.Body.Length + 1));
				Interlocked.Exchange(ref _drained, null)?.TrySetResult();

				return message;
			}

			if (!await _received.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
			{
				throw Ended();
			}
		}
	}

	/// <summary>Asks the server for a service. For the client.</summary>
	/// <param name="serviceName">The service.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the server accepted it.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	public ValueTask RequestServiceAsync(string serviceName, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Waits for the client's service request and accepts it, or disconnects. For the server.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the accepted service.</returns>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the connection has ended, also because the service is not provided or not permitted.
	/// </exception>
	public ValueTask<string> AcceptServiceAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Exchanges the keys again. A call during an exchange joins it.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the new keys are in use in both directions.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the connection ends first.</exception>
	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Sends SSH_MSG_DISCONNECT and closes. Nothing queued is sent after it.</summary>
	/// <param name="reason">The reason.</param>
	/// <param name="description">The description, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the connection is closed.</returns>
	public async ValueTask DisconnectAsync(SshDisconnectReason reason = SshDisconnectReason.ByApplication, string? description = null, CancellationToken cancellationToken = default)
	{
		// Refuses a reserved reason before anything changes.
		byte[] payload = SshTransportMessages.Disconnect(reason, description ?? string.Empty);
		SshDisconnectedException error = new("The connection was closed by this side.")
		{
			DisconnectReason = reason,
			Disconnect = new SshDisconnect { Reason = reason, Description = description ?? string.Empty, SentByPeer = false },
		};

		await EndAsync(error, payload, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await DisconnectAsync().ConfigureAwait(false);
		await _reading.ConfigureAwait(false);
		await _sending.WaitAsync().ConfigureAwait(false);

		try
		{
			_writer.Release();
			_compressor?.Dispose();
			_compressor = null;
		}
		finally
		{
			_sending.Release();
		}

		_reader.Release();
		_decompressor?.Dispose();
		_decompressor = null;
		KeyExchangeState?.Dispose();
		_lifetime.Dispose();
	}

	private static SshIdentification LibraryIdentification()
	{
		Version? version = typeof(SshTransport).Assembly.GetName().Version;

		return new SshIdentification($"GoldBull_{version?.Major}.{version?.Minor}");
	}

	private static async ValueTask<SshTransport> StartAsync(ISshCarrier carrier, SshTransportOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(carrier);
		SshTransport transport;

		try
		{
			ArgumentNullException.ThrowIfNull(options);
			options.Validate();
			transport = new SshTransport(carrier, options);
		}
		catch (ArgumentException)
		{
			await carrier.DisposeAsync().ConfigureAwait(false);

			throw;
		}

		try
		{
			await transport.HandshakeAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			await transport.EndAsync(transport._handshakeExpired ? Expired() : exception).ConfigureAwait(false);
			await transport.DisposeAsync().ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();

			// The one caller of a failed connection gets the reason itself, a failed negotiation with its category.
			throw transport._end!;
		}

		transport._reading = Task.Run(transport.ReadLoopAsync, CancellationToken.None);

		return transport;
	}

	private static SshDisconnectedException Expired() => new("The handshake did not finish in time.")
	{
		DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
		Disconnect = new SshDisconnect { Reason = SshDisconnectReason.KeyExchangeFailed, SentByPeer = false },
	};

	/// <summary>Runs the identification exchange and the first key exchange.</summary>
	private async ValueTask HandshakeAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenRegistration registration = cancellationToken.UnsafeRegister(
			static state => ((CancellationTokenSource)state!).Cancel(), _lifetime);
		using CancellationTokenSource limit = new(_options.Limits.HandshakeTimeout, _options.TimeProvider);
		using CancellationTokenRegistration expiry = limit.Token.UnsafeRegister(
			static state =>
			{
				SshTransport transport = (SshTransport)state!;
				transport._handshakeExpired = true;
				transport._lifetime.Cancel();
			},
			this);
		SshClientTransportOptions? client = _options as SshClientTransportOptions;
		IEnumerable<string> earlier = (_options as SshServerTransportOptions)?.PreIdentificationLines ?? [];

		await SshIdentificationExchange
			.SendAsync(_output, [.. earlier, Encoding.ASCII.GetString(_ownLine)], _lifetime.Token)
			.ConfigureAwait(false);

		Action<string>? listener = client is null
			? null
			: line => client.PreIdentificationLineListener?.Invoke(SshPeerText.ForTerminal(line));
		_peerLine = await SshIdentificationExchange.ReceiveAsync(_input, _options.Limits, listener, _lifetime.Token).ConfigureAwait(false);
		PeerIdentification = SshIdentification.Parse(_peerLine);

		if (client is { SendGuessedKeyExchange: true })
		{
			await SendGuessAsync().ConfigureAwait(false);
		}
		else
		{
			await SendKexInitAsync().ConfigureAwait(false);
		}

		SshPacket packet = await ReadExchangeMessageAsync().ConfigureAwait(false);

		if (packet.Payload.Span[0] != SshMessageNumbers.KEXINIT)
		{
			throw Violation("The key exchange init was expected.");
		}

		await ExchangeKeysAsync(packet).ConfigureAwait(false);
	}

	/// <summary>Sends a message of the running key exchange method.</summary>
	internal async ValueTask SendExchangeAsync(byte[] payload)
	{
		await _sending.WaitAsync(_lifetime.Token).ConfigureAwait(false);

		try
		{
			await WriteAsync(payload).ConfigureAwait(false);
		}
		finally
		{
			_sending.Release();
		}
	}

	/// <summary>Compresses and writes one packet. The caller holds the sending lock.</summary>
	private async ValueTask WriteAsync(byte[] payload)
	{
		ReadOnlyMemory<byte> data = payload;

		if (_compressor is not null)
		{
			ArrayBufferWriter<byte> compressed = new();
			_compressor.Compress(payload, compressed);
			data = compressed.WrittenMemory;
		}

		try
		{
			await _writer.WriteAsync(data, _lifetime.Token).ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			throw new SshDisconnectedException("The connection was lost.", exception) { DisconnectReason = SshDisconnectReason.ConnectionLost };
		}
	}
}
