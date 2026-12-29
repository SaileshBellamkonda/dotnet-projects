// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// A scripted peer on one end of an in-memory connection and the transport under test on the other. It counts its
/// packets as RFC 4253 section 6.4 does, so a test can name sequence numbers.
/// </summary>
internal sealed class PeerSession : IAsyncDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private bool _macSend;
	private bool _macReceive;
	private ZlibPeer? _deflate;
	private ZlibPeer? _inflate;
	private bool _compresses;
	private bool _decompresses;

	public PeerSession()
	{
		(SutEnd, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		PeerEnd = far;
		Peer = new ScriptedPeer(far);
		_timeout.CancelAfter(TimeSpan.FromSeconds(20));
	}

	public InMemoryCarrier SutEnd { get; }

	public InMemoryCarrier PeerEnd { get; }

	public ScriptedPeer Peer { get; }

	public CancellationToken Token => _timeout.Token;

	/// <summary>Gets or sets a value indicating whether the peer appends <see cref="SequenceMac"/> tags after NEWKEYS.</summary>
	public bool UsesMac { get; set; }

	/// <summary>Gets or sets a value indicating whether the peer restarts its counters at NEWKEYS.</summary>
	public bool Strict { get; set; }

	/// <summary>Gets the latest payload read, as it was on the wire.</summary>
	public byte[] LastWirePayload { get; private set; } = [];

	public uint SendSequenceNumber { get; private set; }

	public uint ReceiveSequenceNumber { get; private set; }

	/// <summary>Gets the identification line of the side under test, without CR LF.</summary>
	public string SutIdentification { get; private set; } = string.Empty;

	/// <summary>Gets the latest SSH_MSG_KEXINIT of the side under test.</summary>
	public byte[] SutKexInit { get; private set; } = [];

	public static SshClientTransportOptions ClientOptions(TestRegistry? registry = null) =>
		new() { Registry = registry ?? TestRegistry.Default(), HostName = "server.example", HostKeyVerifier = new RecordingVerifier() };

	public static SshServerTransportOptions ServerOptions(TestRegistry? registry = null) =>
		new() { Registry = registry ?? TestRegistry.Default(), HostKeys = [new ToySigner(TestRegistry.HOST_KEY)] };

	public Task<SshTransport> StartClient(SshClientTransportOptions? options = null) =>
		SshTransport.ConnectAsync(SutEnd, options ?? ClientOptions(), Token).AsTask();

	public Task<SshTransport> StartServer(SshServerTransportOptions? options = null) =>
		SshTransport.AcceptAsync(SutEnd, options ?? ServerOptions(), Token).AsTask();

	/// <summary>Compresses what the peer sends from here on, with a new stream now and after every NEWKEYS.</summary>
	public void StartCompressing()
	{
		_compresses = true;
		_deflate = Replace(_deflate, create: true);
	}

	/// <summary>Decompresses what the peer reads from here on, with a new stream now and after every NEWKEYS.</summary>
	public void StartDecompressing()
	{
		_decompresses = true;
		_inflate = Replace(_inflate, create: true);
	}

	public async Task SendAsync(byte[] payload)
	{
		byte[] frame = new PeerPacketFrame { Payload = _deflate?.Compress(payload) ?? payload }.ToArray();
		byte[] tag = _macSend ? SequenceMac.Tag(SendSequenceNumber, frame) : [];
		await Peer.SendBytesAsync((byte[])[.. frame, .. tag], Token);
		SendSequenceNumber++;

		if (payload is [SshMessageNumbers.NEWKEYS, ..])
		{
			_deflate = Replace(_deflate, _compresses);
			_macSend = UsesMac;
			SendSequenceNumber = Strict ? 0 : SendSequenceNumber;
		}
	}

	public async Task<byte[]> ReadAsync()
	{
		byte[] payload = await Peer.ReadPacketAsync(Token);

		if (_macReceive)
		{
			await Peer.ReadBytesAsync(32, Token);
		}

		ReceiveSequenceNumber++;
		LastWirePayload = payload;

		if (_inflate is not null)
		{
			payload = _inflate.Decompress(payload);
		}

		if (payload is [SshMessageNumbers.NEWKEYS, ..])
		{
			_inflate = Replace(_inflate, _decompresses);
			_macReceive = UsesMac;
			ReceiveSequenceNumber = Strict ? 0 : ReceiveSequenceNumber;
		}

		return payload;
	}

	/// <summary>Reads the next packet and checks its message number.</summary>
	public async Task<byte[]> ExpectAsync(byte message)
	{
		byte[] payload = await ReadAsync();
		Assert.Equal(message, payload[0]);

		return payload;
	}

	/// <summary>Reads the next packet, which is SSH_MSG_UNIMPLEMENTED, and returns the number it names.</summary>
	public async Task<uint> ExpectUnimplementedAsync()
	{
		PeerDataReader payload = new(await ExpectAsync(SshMessageNumbers.UNIMPLEMENTED));
		payload.ReadByte();

		return payload.ReadUInt32();
	}

	/// <summary>Expects SSH_MSG_DISCONNECT, after key exchange messages that may be on their way, and then nothing.</summary>
	public async Task ExpectDisconnectAsync(SshDisconnectReason reason)
	{
		byte[] payload = await ReadAsync();

		while (payload[0] is >= SshMessageNumbers.KEXINIT and <= SshMessageNumbers.KEY_EXCHANGE_METHOD_LAST)
		{
			payload = await ReadAsync();
		}

		PeerDataReader disconnect = new(payload);
		Assert.Equal(SshMessageNumbers.DISCONNECT, disconnect.ReadByte());
		Assert.Equal((uint)reason, disconnect.ReadUInt32());
		Assert.Empty(await Peer.ReadToEndAsync(Token));
	}

	public async Task ReadIdentificationAsync()
	{
		byte[] line = await Peer.ReadLineAsync(Token);
		Assert.True(line.Length >= 2 && line[^2] == (byte)'\r', "The line ends in CR LF.");
		SutIdentification = Encoding.UTF8.GetString(line.AsSpan(..^2));
	}

	public async Task ExchangeIdentificationAsync()
	{
		await Peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await ReadIdentificationAsync();
	}

	public async Task<byte[]> ReadKexInitAsync() => SutKexInit = await ExpectAsync(SshMessageNumbers.KEXINIT);

	public async Task ExchangeKexInitAsync(PeerKexInit? init = null)
	{
		init ??= new PeerKexInit();
		await SendAsync(init.ToPayload());
		await ReadKexInitAsync();
	}

	/// <summary>Runs the toy method and NEWKEYS as the peer of the side under test.</summary>
	public async Task RunMethodAsync(bool sutIsServer, string hostKeyIdentity = "first")
	{
		if (sutIsServer)
		{
			await SendAsync(ClientMessage());
			await ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);
		}
		else
		{
			await ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
			await SendAsync(ServerMessage(hostKeyIdentity));
		}

		await SendAsync([SshMessageNumbers.NEWKEYS]);
		await ExpectAsync(SshMessageNumbers.NEWKEYS);
	}

	public static byte[] ClientMessage() =>
		new PeerDataWriter().WriteByte(ToyKeyExchange.CLIENT_MESSAGE).WriteString(ToyKeyExchange.ClientValue.Span).ToArray();

	public static byte[] ServerMessage(string hostKeyIdentity = "first") =>
		new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(ToySigner.Blob(TestRegistry.HOST_KEY, hostKeyIdentity))
			.WriteString(ToyKeyExchange.ServerValue.Span)
			.WriteString(new PeerDataWriter().WriteString(TestRegistry.HOST_KEY).WriteString("signature").ToArray())
			.ToArray();

	public async Task<SshTransport> ConnectServerAsync(SshServerTransportOptions? options = null, PeerKexInit? init = null)
	{
		Task<SshTransport> transport = StartServer(options);
		await ExchangeIdentificationAsync();
		await ExchangeKexInitAsync(init);
		await RunMethodAsync(sutIsServer: true);

		return await transport;
	}

	public async Task<SshTransport> ConnectClientAsync(SshClientTransportOptions? options = null, PeerKexInit? init = null)
	{
		Task<SshTransport> transport = StartClient(options);
		await ExchangeIdentificationAsync();
		await ExchangeKexInitAsync(init);
		await RunMethodAsync(sutIsServer: false);

		return await transport;
	}

	/// <summary>Runs a re-exchange that the peer starts.</summary>
	public async Task RekeyAsync(bool sutIsServer, PeerKexInit? init = null)
	{
		await ExchangeKexInitAsync(init);
		await RunMethodAsync(sutIsServer);
	}

	public async ValueTask DisposeAsync()
	{
		await Peer.DisposeAsync();
		_timeout.Dispose();
		_deflate?.Dispose();
		_inflate?.Dispose();
	}

	private static ZlibPeer? Replace(ZlibPeer? current, bool create)
	{
		current?.Dispose();

		return create ? new ZlibPeer() : null;
	}
}
