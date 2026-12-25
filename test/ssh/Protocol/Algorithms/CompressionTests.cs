// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH003 // Delayed compression is experimental.

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>
/// Compression of RFC 4253 section 6.2, delayed compression of draft-miller-secsh-compression-delayed-00 section 3 and
/// the delay-compression extension of RFC 8308 section 3.2.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CompressionTests
{
	private const string ZLIB = "zlib";
	private const string DELAYED = "zlib@openssh.com";
	private const string DELAY_EXTENSION = "delay-compression";

	[Fact]
	[Trait("Case", "TC-COMPRESSION-001")]
	public void DefaultCompression_IsNone()
	{
		ServiceCollection services = new();
		services.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal([SshCompressionNames.NONE], TestHost.Registry(provider).Compressions.Names);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-002")]
	public async Task Zlib_CompressesBothDirectionsAfterNewKeys()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: true, SshZlibCompression.Zlib, ZLIB);
		session.StartDecompressing();
		session.StartCompressing();

		for (byte value = 0; value < 3; value++)
		{
			await RoundTripAsync(session, transport, Data(value, 2000));
			Assert.True(session.LastWirePayload.Length < 200);
		}
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-003")]
	public async Task CompressionContext_SpansPackets()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: true, SshZlibCompression.Zlib, ZLIB);
		session.StartDecompressing();
		byte[] random = RandomNumberGenerator.GetBytes(1024);

		for (int packet = 0; packet < 2; packet++)
		{
			await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, random), session.Token);
			await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
		}

		Assert.True(session.LastWirePayload.Length < 100);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-004")]
	public async Task EachPacket_DecodesWhenItArrives()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: true, SshZlibCompression.Zlib, ZLIB);
		session.StartDecompressing();

		for (byte value = 0; value < 10; value++)
		{
			await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[] { value }), session.Token);

			Assert.Equal([SshMessageNumbers.CHANNEL_DATA, value], await session.ReadAsync());
		}
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-005")]
	public async Task OnlyThePayload_IsCompressed()
	{
		await using PeerSession session = new() { UsesMac = true };
		SshServerTransportOptions options = Server(SshZlibCompression.Zlib);
		options.Registry.Ciphers.Replace(new PlainCipher(TestRegistry.CIPHER) { MacMode = SshCipherMacMode.Separate });
		await using SshTransport transport = await session.ConnectServerAsync(options, Init(ZLIB, ZLIB));
		await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[10_000]), session.Token);

		byte[] length = await session.Peer.ReadBytesAsync(4, session.Token);
		byte[] rest = await session.Peer.ReadBytesAsync((int)BinaryPrimitives.ReadUInt32BigEndian(length), session.Token);
		byte[] tag = await session.Peer.ReadBytesAsync(32, session.Token);
		byte[] payload = rest[1..^rest[0]];
		using ZlibPeer zlib = new();

		Assert.True(payload.Length < 100);
		Assert.Equal(SequenceMac.Tag(session.ReceiveSequenceNumber, (byte[])[.. length, .. rest]), tag);
		Assert.Equal(10_001, zlib.Decompress(payload).Length);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-006")]
	public async Task Compression_IsPerDirection()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await session.ConnectServerAsync(Server(SshZlibCompression.Zlib), Init(ZLIB, "none"));
		session.StartCompressing();

		await RoundTripAsync(session, transport, Data(1, 500));

		Assert.True(session.LastWirePayload.Length > 500);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-007")]
	public async Task Rekey_StartsANewStream()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: true, SshZlibCompression.Zlib, ZLIB);
		session.StartDecompressing();
		session.StartCompressing();
		await RoundTripAsync(session, transport, Data(1, 500));
		await session.RekeyAsync(sutIsServer: true, Init(ZLIB, ZLIB));

		await RoundTripAsync(session, transport, Data(1, 500));

		Assert.Equal(0x78, session.LastWirePayload[0]);
	}

	[Theory]
	[InlineData("FFFF000000")]
	[InlineData("789C07000000")]
	[InlineData("789C0005")]
	[Trait("Case", "TC-COMPRESSION-008")]
	public async Task CorruptStream_IsACompressionError(string bytes)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: true, SshZlibCompression.Zlib, ZLIB);
		session.StartDecompressing();
		await session.SendAsync(Convert.FromHexString(bytes));

		await session.ExpectDisconnectAsync(SshDisconnectReason.CompressionError);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-009")]
	public async Task DecompressionBomb_StopsAtTheMaximum()
	{
		const int MAXIMUM = 256 * 1024;
		using ZlibPeer zlib = new();
		byte[] bomb = zlib.Compress(new byte[100 * 1024 * 1024]);
		Assert.True(bomb.Length < MAXIMUM);
		using ISshDecompressor decompressor = SshZlibCompression.Zlib.CreateDecompressor();
		ArrayBufferWriter<byte> output = new();

		SshException exception = Assert.Throws<SshException>(() => decompressor.Decompress(bomb, output, MAXIMUM));

		Assert.Equal(SshDisconnectReason.CompressionError, exception.DisconnectReason);
		Assert.True(output.Capacity <= 4 * MAXIMUM);

		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: true, SshZlibCompression.Zlib, ZLIB);
		session.StartDecompressing();
		await session.SendAsync(bomb);

		await session.ExpectDisconnectAsync(SshDisconnectReason.CompressionError);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-COMPRESSION-010")]
	public async Task DelayedZlib_StartsAfterSuccess(bool sutIsServer)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer, SshZlibCompression.Delayed, DELAYED);
		await RoundTripAsync(session, transport, Data(1, 500));
		Assert.True(session.LastWirePayload.Length > 500);

		await SucceedAsync(session, transport, sutIsServer);
		session.StartDecompressing();
		session.StartCompressing();
		await RoundTripAsync(session, transport, Data(2, 500));

		Assert.True(session.LastWirePayload.Length < 100);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-011")]
	public async Task CompressedPacket_BeforeAuthentication_IsNotInflated()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: true, SshZlibCompression.Delayed, DELAYED);
		using ZlibPeer zlib = new();
		byte[] compressed = zlib.Compress(Data(1, 10));
		Assert.Equal(0x78, compressed[0]);
		await session.SendAsync(compressed);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-012")]
	public async Task Client_SendsNothingWhileAuthenticationIsUnanswered()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: false, SshZlibCompression.Delayed, DELAYED);
		await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_REQUEST, default), session.Token);
		await session.ExpectAsync(SshMessageNumbers.USERAUTH_REQUEST);
		Task queued = transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[500]), session.Token).AsTask();
		Task<byte[]> next = session.ReadAsync();
		await Task.Delay(200, session.Token);
		Assert.False(next.IsCompleted);

		session.StartDecompressing();
		await SucceedAsync(session, transport, sutIsServer: false);

		Assert.Equal(SshMessageNumbers.CHANNEL_DATA, (await next)[0]);
		await queued;
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-COMPRESSION-013")]
	public async Task DelayedStream_StartsFresh(bool sutIsServer)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer, SshZlibCompression.Delayed, DELAYED);
		await SucceedAsync(session, transport, sutIsServer);
		session.StartDecompressing();
		session.StartCompressing();

		await RoundTripAsync(session, transport, Data(1, 500));

		Assert.Equal(0x78, session.LastWirePayload[0]);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-014")]
	public async Task DelayedCompression_StaysOnAfterARekey()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectAsync(session, sutIsServer: true, SshZlibCompression.Delayed, DELAYED);
		await SucceedAsync(session, transport, sutIsServer: true);
		session.StartDecompressing();
		session.StartCompressing();
		await session.RekeyAsync(sutIsServer: true, Init(DELAYED, DELAYED));

		await RoundTripAsync(session, transport, Data(1, 500));

		Assert.True(session.LastWirePayload.Length < 100);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-COMPRESSION-015")]
	public async Task DelayCompression_TakesEffect(bool sutIsServer)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectDelayAsync(session, sutIsServer, ZLIB, ZLIB);
		await SucceedAsync(session, transport, sutIsServer);
		await ExchangeNewCompressAsync(session, sutIsServer);

		await RoundTripAsync(session, transport, Data(1, 500));

		Assert.True(session.LastWirePayload.Length < 100);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-COMPRESSION-016")]
	public async Task DelayCompression_FromOneSide_ChangesNothing(bool sutIsServer)
	{
		await using PeerSession session = new();

		// The server is configured and the peer is silent, or the peer sends it and the client is not configured.
		await using SshTransport transport = sutIsServer
			? await ConnectDelayAsync(session, sutIsServer, peerClientToServer: null, peerServerToClient: null)
			: await ConnectDelayAsync(session, sutIsServer, ZLIB, ZLIB, configured: false);
		await SucceedAsync(session, transport, sutIsServer);

		await RoundTripAsync(session, transport, Data(1, 500));

		Assert.True(session.LastWirePayload.Length > 500);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-COMPRESSION-017")]
	public async Task DelayCompression_WithoutACommonEntry_IsACompressionError(bool clientToServer)
	{
		await using PeerSession session = new();
		string other = "other@goldbull.test";

		_ = await ConnectDelayAsync(session, sutIsServer: true, clientToServer ? other : ZLIB, clientToServer ? ZLIB : other);

		await session.ExpectDisconnectAsync(SshDisconnectReason.CompressionError);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-018")]
	public async Task DelayCompression_NeverNamesADelayedStart()
	{
		Assert.ThrowsAny<ArgumentException>(static () => new SshDelayCompression([DELAYED], [ZLIB]));
		Assert.ThrowsAny<ArgumentException>(static () => new SshDelayCompression([ZLIB], [DELAYED]));

		await using PeerSession session = new();
		_ = await ConnectDelayAsync(session, sutIsServer: true, $"{ZLIB},{DELAYED}", ZLIB);

		await session.ExpectDisconnectAsync(SshDisconnectReason.CompressionError);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-019")]
	public async Task Client_SendsNewCompressNext()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectDelayAsync(session, sutIsServer: false, ZLIB, ZLIB);
		await SucceedAsync(session, transport, sutIsServer: false);

		// Data queued as soon as the caller sees the success must not overtake NEWCOMPRESS.
		Task queued = transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[500]), session.Token).AsTask();

		await session.ExpectAsync(SshMessageNumbers.NEWCOMPRESS);
		session.StartDecompressing();
		await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
		await queued;
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-COMPRESSION-020")]
	public async Task Server_ReadsTheOldCompressionUntilNewCompress(bool sends)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectDelayAsync(session, sutIsServer: true, ZLIB, ZLIB);
		await SucceedAsync(session, transport, sutIsServer: true);

		for (byte value = 0; value < 3; value++)
		{
			await ReceiveAsync(session, transport, Data(value, 500));
		}

		if (sends)
		{
			await session.SendAsync([SshMessageNumbers.NEWCOMPRESS]);
			session.StartCompressing();
		}

		await ReceiveAsync(session, transport, Data(9, 500));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[Trait("Case", "TC-COMPRESSION-021")]
	public async Task UnexpectedNewCompress_IsAProtocolError(int run)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectDelayAsync(session, sutIsServer: true, run == 0 ? null : ZLIB, run == 0 ? null : ZLIB);

		if (run != 1)
		{
			await SucceedAsync(session, transport, sutIsServer: true);
		}

		if (run == 2)
		{
			session.StartDecompressing();
			await session.SendAsync([SshMessageNumbers.NEWCOMPRESS]);
			session.StartCompressing();
		}

		await session.SendAsync([SshMessageNumbers.NEWCOMPRESS]);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-022")]
	public async Task UnchangedAlgorithm_RestartsItsState()
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectDelayAsync(session, sutIsServer: true, ZLIB, ZLIB, negotiated: ZLIB);
		await RoundTripAsync(session, transport, Data(1, 500));
		await SucceedAsync(session, transport, sutIsServer: true);
		session.StartDecompressing();
		await session.SendAsync([SshMessageNumbers.NEWCOMPRESS]);
		session.StartCompressing();

		await RoundTripAsync(session, transport, Data(1, 500));

		Assert.Equal(0x78, session.LastWirePayload[0]);
	}

	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	[Trait("Case", "TC-COMPRESSION-023")]
	public async Task NoRekey_StartsBeforeTheTrigger(bool sutIsServer, bool agreed)
	{
		await using PeerSession session = new();
		await using SshTransport transport = await ConnectDelayAsync(
			session,
			sutIsServer,
			agreed ? ZLIB : null,
			agreed ? ZLIB : null,
			dataLimit: 64 * 1024);

		for (int packet = 0; packet < 8; packet++)
		{
			await transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_DATA, new byte[32 * 1024]), session.Token);
			await session.ExpectAsync(SshMessageNumbers.CHANNEL_DATA);
		}

		if (sutIsServer)
		{
			await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);
			await session.ExpectAsync(SshMessageNumbers.USERAUTH_SUCCESS);
		}
		else
		{
			await session.SendAsync([SshMessageNumbers.USERAUTH_SUCCESS]);

			if (agreed)
			{
				await session.ExpectAsync(SshMessageNumbers.NEWCOMPRESS);
			}
		}
	}

	// RFC 4253 section 6.2: one stream over many payloads, each flushed so that it decodes on arrival. The delayed
	// name carries the same stream and only starts later.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-COMPRESSION-004")]
	public void Stream_RestoresEveryPayloadOfAnyLength(bool delayed)
	{
		SshZlibCompression method = delayed ? SshZlibCompression.Delayed : SshZlibCompression.Zlib;
		Assert.Equal((delayed ? DELAYED : ZLIB, delayed), (method.Name, method.StartsAfterAuthentication));
		using ISshCompressor compressor = method.CreateCompressor();
		using ISshDecompressor decompressor = method.CreateDecompressor();

		foreach (int length in (int[])[1, 2, 500, 4095, 4096, 4097, 65_536, 1])
		{
			byte[] payload = RandomNumberGenerator.GetBytes(length);
			ArrayBufferWriter<byte> compressed = new();
			ArrayBufferWriter<byte> restored = new();

			compressor.Compress(payload, compressed);
			decompressor.Decompress(compressed.WrittenSpan, restored, length);

			Assert.Equal(payload, restored.WrittenSpan.ToArray());
		}
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-009")]
	public void OneByteOverTheMaximum_IsRefused()
	{
		using ZlibPeer zlib = new();
		using ISshDecompressor decompressor = SshZlibCompression.Zlib.CreateDecompressor();
		ArrayBufferWriter<byte> output = new();

		SshException exception = Assert.Throws<SshException>(() => decompressor.Decompress(zlib.Compress(new byte[10_001]), output, 10_000));

		Assert.Equal(SshDisconnectReason.CompressionError, exception.DisconnectReason);
		Assert.True(output.WrittenCount <= 10_000);
		Assert.Throws<ArgumentOutOfRangeException>(() => decompressor.Decompress([0x78], output, -1));
	}

	// A header that asks for a preset dictionary (RFC 1950 section 2.2), which SSH never gives.
	[Fact]
	[Trait("Case", "TC-COMPRESSION-008")]
	public void PresetDictionary_IsACompressionError()
	{
		using ISshDecompressor decompressor = SshZlibCompression.Zlib.CreateDecompressor();

		SshException exception = Assert.Throws<SshException>(
			() => decompressor.Decompress(Convert.FromHexString("78200000000100"), new ArrayBufferWriter<byte>(), 100));

		Assert.Equal(SshDisconnectReason.CompressionError, exception.DisconnectReason);
	}

	// The compressed data of a packet is as secret as the packet, so the buffer that held it is cleared, also when
	// the data is refused. The buffer is private, so the test reads it directly.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-COMPRESSION-008")]
	public void Decompressor_ClearsItsInputAfterEachCall(bool valid)
	{
		using ISshCompressor compressor = SshZlibCompression.Zlib.CreateCompressor();
		using ISshDecompressor decompressor = SshZlibCompression.Zlib.CreateDecompressor();
		ArrayBufferWriter<byte> compressed = new();
		compressor.Compress("a secret payload"u8, compressed);
		ArrayBufferWriter<byte> output = new();

		if (valid)
		{
			decompressor.Decompress(compressed.WrittenSpan, output, 100);
		}
		else
		{
			Assert.Throws<SshException>(() => decompressor.Decompress(compressed.WrittenSpan, output, 1));
		}

		MemoryStream input = (MemoryStream)decompressor.GetType().GetField("_input", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(decompressor)!;

		Assert.Equal(compressed.WrittenCount, input.Length);
		Assert.Equal(new byte[compressed.WrittenCount], input.ToArray());
	}

	// A stream that ends inside the connection carries nothing further.
	[Fact]
	[Trait("Case", "TC-COMPRESSION-008")]
	public void DataAfterTheEndOfTheStream_IsACompressionError()
	{
		using MemoryStream finished = new();

		using (ZLibStream deflater = new(finished, CompressionMode.Compress, leaveOpen: true))
		{
			deflater.Write([SshMessageNumbers.IGNORE]);
		}

		using ISshDecompressor decompressor = SshZlibCompression.Zlib.CreateDecompressor();
		ArrayBufferWriter<byte> output = new();
		decompressor.Decompress(finished.ToArray(), output, 100);

		SshException exception = Assert.Throws<SshException>(() => decompressor.Decompress([0, 0, 0xff, 0xff], output, 100));

		Assert.Equal(SshDisconnectReason.CompressionError, exception.DisconnectReason);
		Assert.Equal([SshMessageNumbers.IGNORE], output.WrittenSpan.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-COMPRESSION-001")]
	public void None_LeavesPayloadsAsTheyAre_WithinTheMaximum()
	{
		SshNoCompression none = new();
		using ISshCompressor compressor = none.CreateCompressor();
		using ISshDecompressor decompressor = none.CreateDecompressor();
		ArrayBufferWriter<byte> compressed = new();
		ArrayBufferWriter<byte> restored = new();

		compressor.Compress([1, 2, 3], compressed);
		decompressor.Decompress(compressed.WrittenSpan, restored, 3);

		Assert.Equal((SshCompressionNames.NONE, false), (none.Name, none.StartsAfterAuthentication));
		Assert.Equal([1, 2, 3], restored.WrittenSpan.ToArray());
		SshException exception = Assert.Throws<SshException>(() => decompressor.Decompress([1, 2, 3], new ArrayBufferWriter<byte>(), 2));
		Assert.Equal(SshDisconnectReason.CompressionError, exception.DisconnectReason);
	}

	private static byte[] Data(byte value, int length) =>
		[SshMessageNumbers.CHANNEL_DATA, .. Enumerable.Repeat(value, length)];

	private static PeerKexInit Init(string clientToServer, string serverToClient) =>
		new() { CompressionClientToServer = [clientToServer], CompressionServerToClient = [serverToClient] };

	private static SshServerTransportOptions Server(ISshCompressionAlgorithm compression)
	{
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Compressions.Insert(0, compression);

		return options;
	}

	private static async Task<SshTransport> ConnectAsync(PeerSession session, bool sutIsServer, ISshCompressionAlgorithm compression, string name)
	{
		PeerKexInit init = Init(name, name);

		if (sutIsServer)
		{
			return await session.ConnectServerAsync(Server(compression), init);
		}

		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Registry.Compressions.Insert(0, compression);

		return await session.ConnectClientAsync(options, init);
	}

	/// <summary>Connects and exchanges the delay-compression extension; a <see langword="null"/> list sends none.</summary>
	private static async Task<SshTransport> ConnectDelayAsync(
		PeerSession session,
		bool sutIsServer,
		string? peerClientToServer,
		string? peerServerToClient,
		bool configured = true,
		string negotiated = "none",
		long? dataLimit = null)
	{
		PeerKexInit init = Init(negotiated, negotiated) with { KeyExchange = [TestRegistry.KEY_EXCHANGE, sutIsServer ? "ext-info-c" : "ext-info-s"] };
		SshTransport transport;

		if (sutIsServer)
		{
			transport = await session.ConnectServerAsync(Prepare(PeerSession.ServerOptions(), configured, dataLimit), init);
		}
		else
		{
			transport = await session.ConnectClientAsync(Prepare(PeerSession.ClientOptions(), configured, dataLimit), init);
		}

		// A negotiated zlib also covers the extension messages.
		if (negotiated == ZLIB)
		{
			session.StartDecompressing();
			session.StartCompressing();
		}

		if (peerClientToServer is not null && peerServerToClient is not null)
		{
			byte[] value = new PeerDataWriter().WriteNameList(peerClientToServer).WriteNameList(peerServerToClient).ToArray();
			await session.SendAsync(new PeerDataWriter()
				.WriteByte(SshMessageNumbers.EXT_INFO)
				.WriteUInt32(1)
				.WriteString(DELAY_EXTENSION)
				.WriteString(value)
				.ToArray());
		}

		if (configured)
		{
			await session.ExpectAsync(SshMessageNumbers.EXT_INFO);
		}

		return transport;
	}

	private static T Prepare<T>(T options, bool configured, long? dataLimit)
		where T : SshTransportOptions
	{
		options.Registry.Compressions.Insert(0, SshZlibCompression.Zlib);

		if (configured)
		{
			options.Extensions = [new SshDelayCompression([ZLIB], [ZLIB])];
		}

		if (dataLimit is long limit)
		{
			options.Limits.ReExchangeDataLimit = limit;
		}

		return options;
	}

	private static async Task SucceedAsync(PeerSession session, SshTransport transport, bool sutIsServer)
	{
		if (sutIsServer)
		{
			// As a real server does, answer a request: that also shows that everything sent before it has been read.
			await session.SendAsync([SshMessageNumbers.USERAUTH_REQUEST]);
			Assert.Equal(SshMessageNumbers.USERAUTH_REQUEST, (await transport.ReceiveAsync(session.Token)).Number);
			await transport.SendAsync(new SshMessage(SshMessageNumbers.USERAUTH_SUCCESS, default), session.Token);
			await session.ExpectAsync(SshMessageNumbers.USERAUTH_SUCCESS);
		}
		else
		{
			await session.SendAsync([SshMessageNumbers.USERAUTH_SUCCESS]);
			Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await transport.ReceiveAsync(session.Token)).Number);
		}
	}

	/// <summary>Switches both directions on once delay-compression has taken effect.</summary>
	private static async Task ExchangeNewCompressAsync(PeerSession session, bool sutIsServer)
	{
		if (sutIsServer)
		{
			session.StartDecompressing();
			await session.SendAsync([SshMessageNumbers.NEWCOMPRESS]);
			session.StartCompressing();
		}
		else
		{
			await session.ExpectAsync(SshMessageNumbers.NEWCOMPRESS);
			session.StartDecompressing();
			session.StartCompressing();
		}
	}

	private static async Task ReceiveAsync(PeerSession session, SshTransport transport, byte[] payload)
	{
		await session.SendAsync(payload);

		SshMessage received = await transport.ReceiveAsync(session.Token);

		Assert.Equal(payload[0], received.Number);
		Assert.Equal(payload[1..], received.Body.ToArray());
	}

	/// <summary>Sends one payload each way and checks that both arrive unchanged.</summary>
	private static async Task RoundTripAsync(PeerSession session, SshTransport transport, byte[] payload)
	{
		await ReceiveAsync(session, transport, payload);
		await transport.SendAsync(new SshMessage(payload[0], payload.AsMemory(1)), session.Token);

		Assert.Equal(payload, await session.ReadAsync());
	}
}
