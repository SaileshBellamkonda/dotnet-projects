// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>The key exchange of RFC 5656 section 4, and the exchange contract that plug-in methods use.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EcdhExchangeTests
{
	[Theory]
	[InlineData(256)]
	[InlineData(384)]
	[InlineData(521)]
	[Trait("Case", "TC-KEX-001")]
	public async Task ServerReply_CarriesKeyPointAndSignature_AndBothSidesDeriveTheSameKeys(int curve)
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		(SshEcdhKeyExchange method, string name, ECCurve parameters, HashAlgorithmName hash) = Curve(curve);
		ToySigner signer = new(TestRegistry.HOST_KEY);
		Task<SshTransport> transport = session.StartServer(KexPeer.Server(method, log, signer));
		using ECDiffieHellman ephemeral = ECDiffieHellman.Create(parameters);
		PeerKexInit init = KexPeer.Init(name);

		(byte[] exchangeHash, byte[] secret) = await RunAsClientAsync(session, init, ephemeral, signer.PublicKey.Blob.ToArray(), hash);
		await using SshTransport connected = await transport;

		Assert.Equal(exchangeHash, Assert.Single(signer.Signed));
		KexPeer.AssertKeys(log, sutIsServer: true, hash, secret, exchangeHash);
	}

	[Theory]
	[InlineData(256)]
	[InlineData(384)]
	[InlineData(521)]
	[Trait("Case", "TC-KEX-001")]
	public async Task Client_VerifiesTheSignature(int curve)
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		(SshEcdhKeyExchange method, string name, ECCurve parameters, HashAlgorithmName hash) = Curve(curve);
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = session.StartClient(KexPeer.Client(method, log, SshEcdsaAlgorithm.NistP256));
		PeerKexInit init = KexPeer.Init(name, EcdsaHostKey.ALGORITHM);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		byte[] point = Point(await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE));
		using ECDiffieHellman ephemeral = ECDiffieHellman.Create(parameters);

		(byte[] exchangeHash, byte[] secret) = await ReplyAsync(session, init, ephemeral, point, hostKey, hash);
		await FinishAsync(session);
		await using SshTransport connected = await transport;

		KexPeer.AssertKeys(log, sutIsServer: false, hash, secret, exchangeHash);
	}

	[Fact]
	[Trait("Case", "TC-KEX-005")]
	public async Task ExchangeHash_CoversTheIdentificationsWithoutLineEndsAndTheInitsAsSent()
	{
		await using PeerSession session = new();
		ToySigner signer = new(TestRegistry.HOST_KEY);
		_ = session.StartServer(KexPeer.Server(SshEcdhKeyExchange.NistP256, new CryptoLog(), signer));
		using ECDiffieHellman ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		PeerKexInit init = KexPeer.Init(SshKeyExchangeNames.ECDH_SHA2_NISTP256) with { Reserved = 7, LanguagesClientToServer = ["en"] };

		(byte[] exchangeHash, _) = await RunAsClientAsync(session, init, ephemeral, signer.PublicKey.Blob.ToArray(), HashAlgorithmName.SHA256);

		Assert.DoesNotContain('\r', session.SutIdentification);
		Assert.Equal(exchangeHash, Assert.Single(signer.Signed));
	}

	[Theory]
	[InlineData(256, "short")]
	[InlineData(256, "off")]
	[InlineData(256, "infinity")]
	[InlineData(256, "prime")]
	[InlineData(384, "short")]
	[InlineData(384, "off")]
	[InlineData(384, "infinity")]
	[InlineData(384, "prime")]
	[InlineData(521, "short")]
	[InlineData(521, "off")]
	[InlineData(521, "infinity")]
	[InlineData(521, "prime")]
	[Trait("Case", "TC-KEX-007")]
	public async Task InvalidPublicValue_FailsBeforeAnyKey(int curve, string kind)
	{
		(SshEcdhKeyExchange method, string name, ECCurve parameters, _) = Curve(curve);
		using ECDiffieHellman ephemeral = ECDiffieHellman.Create(parameters);

		await AssertPointRefusedAsync(method, name, InvalidPoints.Of(kind, KexPeer.Point(ephemeral)));
	}

	[Fact]
	[Trait("Case", "TC-KEX-006")]
	public async Task CompressedPoint_FailsTheExchange()
	{
		using ECDiffieHellman ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		byte[] point = KexPeer.Point(ephemeral);

		await AssertPointRefusedAsync(
			SshEcdhKeyExchange.NistP256,
			SshKeyExchangeNames.ECDH_SHA2_NISTP256,
			[(byte)(2 + (point[^1] & 1)), .. point.AsSpan(1, 32)]);
	}

	[Fact]
	[Trait("Case", "TC-KEX-001")]
	public async Task InitWithBytesAfterThePoint_IsAProtocolError()
	{
		await using PeerSession session = new();
		using ECDiffieHellman ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		Task<SshTransport> transport = session.StartServer(KexPeer.Server(SshEcdhKeyExchange.NistP256, new CryptoLog()));
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(KexPeer.Init(SshKeyExchangeNames.ECDH_SHA2_NISTP256));
		await session.SendAsync([.. ClientPoint(KexPeer.Point(ephemeral)), 0]);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Equal("A key exchange message has bytes after its last field.", exception.Message);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-KEX-008")]
	public async Task SharedSecret_IsAMinimalPositiveMpint(bool topBit)
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = session.StartClient(KexPeer.Client(SshEcdhKeyExchange.NistP256, log, SshEcdsaAlgorithm.NistP256));
		PeerKexInit init = KexPeer.Init(SshKeyExchangeNames.ECDH_SHA2_NISTP256, EcdsaHostKey.ALGORITHM);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		byte[] point = Point(await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE));
		ECDiffieHellman ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);

		// The secret depends on both keys, so the peer makes keys until its secret has the wanted first byte.
		while (topBit ? (KexPeer.Agree(ephemeral, point)[0] & 0x80) == 0 : KexPeer.Agree(ephemeral, point)[0] != 0)
		{
			ephemeral.Dispose();
			ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
		}

		using (ephemeral)
		{
			(byte[] exchangeHash, byte[] secret) = await ReplyAsync(session, init, ephemeral, point, hostKey, HashAlgorithmName.SHA256);
			await FinishAsync(session);
			await using SshTransport connected = await transport;

			KexPeer.AssertKeys(log, sutIsServer: false, HashAlgorithmName.SHA256, secret, exchangeHash);
		}
	}

	[Fact]
	[Trait("Case", "TC-KEX-010")]
	public async Task EphemeralKeys_AreFreshForEveryExchange()
	{
		List<string> points = [];
		using ECDiffieHellman ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);

		for (int connection = 0; connection < 2; connection++)
		{
			await using PeerSession session = new();
			Task<SshTransport> transport = session.StartServer(KexPeer.Server(SshEcdhKeyExchange.NistP256, new CryptoLog()));
			await session.ExchangeIdentificationAsync();
			PeerKexInit init = KexPeer.Init(SshKeyExchangeNames.ECDH_SHA2_NISTP256);

			for (int exchange = 0; exchange <= connection; exchange++)
			{
				await session.ExchangeKexInitAsync(init);
				await session.SendAsync(ClientPoint(KexPeer.Point(ephemeral)));
				PeerDataReader reply = new(await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE));
				reply.ReadByte();
				reply.ReadString();
				points.Add(Convert.ToHexString(reply.ReadString().Span));
				await FinishAsync(session);
			}

			await using SshTransport connected = await transport;
		}

		Assert.Equal(3, points.Distinct(StringComparer.Ordinal).Count());
	}

	[Fact]
	[Trait("Case", "TC-KEX-013")]
	public async Task SessionIdentifier_IsTheFirstExchangeHash()
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = session.StartClient(KexPeer.Client(SshEcdhKeyExchange.NistP256, log, SshEcdsaAlgorithm.NistP256));
		PeerKexInit init = KexPeer.Init(SshKeyExchangeNames.ECDH_SHA2_NISTP256, EcdsaHostKey.ALGORITHM);
		await session.ExchangeIdentificationAsync();
		List<(byte[] Hash, byte[] Secret)> exchanges = [];

		for (int exchange = 0; exchange < 2; exchange++)
		{
			await session.ExchangeKexInitAsync(init);
			byte[] point = Point(await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE));
			using ECDiffieHellman ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
			exchanges.Add(await ReplyAsync(session, init, ephemeral, point, hostKey, HashAlgorithmName.SHA256));
			await FinishAsync(session);
		}

		await using SshTransport connected = await transport;
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await connected.ReceiveAsync(session.Token);

		Assert.NotEqual(exchanges[0].Hash, exchanges[1].Hash);
		Assert.Equal(exchanges[0].Hash, connected.SessionId.ToArray());
		KexPeer.AssertKeys(log, sutIsServer: false, HashAlgorithmName.SHA256, exchanges[1].Secret, exchanges[1].Hash, exchanges[0].Hash);
	}

	[Fact]
	[Trait("Case", "TC-KEX-014")]
	public async Task NewKeys_GoesUnderTheOldKeys_AndTheNextPacketUnderTheNew()
	{
		const string OTHER = "other@goldbull.test";
		await using PeerSession session = new();
		CryptoLog log = new();
		SshServerTransportOptions options = PeerSession.ServerOptions(TestRegistry.Default(log));
		options.Registry.Ciphers.Add(new PlainCipher(OTHER) { Log = log });
		await using SshTransport transport = await session.ConnectServerAsync(options);
		await session.RekeyAsync(sutIsServer: true, new PeerKexInit { CipherClientToServer = [OTHER], CipherServerToClient = [OTHER] });
		await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, default), session.Token);
		await session.ExpectAsync(SshMessageNumbers.GLOBAL_REQUEST);
		await session.SendAsync([SshMessageNumbers.GLOBAL_REQUEST]);
		await transport.ReceiveAsync(session.Token);

		foreach (bool outbound in (bool[])[true, false])
		{
			List<(string Algorithm, byte Message)> packets = [.. log.Packets.Where(packet => packet.Outbound == outbound).Select(static packet => (packet.Algorithm, packet.Message))];
			int newKeys = packets.FindLastIndex(static packet => packet.Message == SshMessageNumbers.NEWKEYS);

			Assert.Equal(TestRegistry.CIPHER, packets[newKeys].Algorithm);
			Assert.Equal(OTHER, packets[newKeys + 1].Algorithm);
		}
	}

	[Fact]
	[Trait("Case", "TC-KEX-015")]
	public async Task PeerThatSkipsNewKeys_IsDisconnected()
	{
		await using PeerSession session = new() { UsesMac = true };
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Replace(new PlainCipher(TestRegistry.CIPHER) { MacMode = SshCipherMacMode.Separate });
		Task<SshTransport> transport = session.StartServer(options);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync();
		await session.SendAsync(PeerSession.ClientMessage());
		await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		byte[] request = new PeerPacketFrame { Payload = new PeerDataWriter().WriteByte(SshMessageNumbers.SERVICE_REQUEST).WriteString("ssh-userauth").ToArray() }.ToArray();

		await session.Peer.SendBytesAsync((byte[])[.. request, .. SequenceMac.Tag(session.SendSequenceNumber, request)], session.Token);

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		// The message that came instead is named.
		Assert.Contains("Message 5 ", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-KEX-036")]
	public async Task PlugInMethod_WithItsOwnFlow_WorksUnderItsNameAndAnAlias(bool alias)
	{
		const string NAME = "server-first@goldbull.test";
		const string ALIAS = "server-first-alias@goldbull.test";
		await using PeerSession session = new();
		CryptoLog clientLog = new();
		CryptoLog serverLog = new();
		TestRegistry client = TestRegistry.Default(clientLog);
		TestRegistry server = TestRegistry.Default(serverLog);

		foreach (TestRegistry registry in (TestRegistry[])[client, server])
		{
			registry.KeyExchanges.Remove(TestRegistry.KEY_EXCHANGE);
			registry.KeyExchanges.Add(new ServerFirstKeyExchange(alias ? ALIAS : NAME));
			registry.KeyExchanges.Add(new ServerFirstKeyExchange(alias ? NAME : ALIAS));
		}

		Task<SshTransport> accepting = SshTransport.AcceptAsync(session.PeerEnd, PeerSession.ServerOptions(server), session.Token).AsTask();
		await using SshTransport connected = await SshTransport.ConnectAsync(session.SutEnd, PeerSession.ClientOptions(client), session.Token);
		await using SshTransport accepted = await accepting;

		Assert.Equal(alias ? ALIAS : NAME, connected.Algorithms?.KeyExchange);
		Assert.Equal(connected.SessionId.ToArray(), accepted.SessionId.ToArray());
		Assert.Equal(
			serverLog.Keys.Single(static key => key.Outbound).KeyAndIv,
			clientLog.Keys.Single(static key => !key.Outbound).KeyAndIv);
	}

	[Theory]
	[InlineData(SshSharedSecretEncoding.Mpint)]
	[InlineData(SshSharedSecretEncoding.ByteString)]
	[Trait("Case", "TC-KEX-038")]
	public async Task PlugInSecret_IsEncodedAsTheMethodDeclares(SshSharedSecretEncoding encoding)
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		byte[] raw = [.. Enumerable.Repeat((byte)0x9c, 32)];
		ToySigner signer = new(TestRegistry.HOST_KEY);
		SshServerTransportOptions options = Plugged(new ToyKeyExchange("raw@goldbull.test") { RawSecret = raw, SharedSecretEncoding = encoding, RequiredSecretLength = 32 }, log);
		options.HostKeys = [signer];
		PeerKexInit init = KexPeer.Init("raw@goldbull.test");

		await using SshTransport transport = await session.ConnectServerAsync(options, init);

		byte[] secret = encoding == SshSharedSecretEncoding.Mpint ? KexPeer.Mpint(raw) : KexPeer.Str(raw);
		byte[] fields = [.. KexPeer.Str(signer.PublicKey.Blob.Span), .. KexPeer.Str(ToyKeyExchange.ClientValue.Span), .. KexPeer.Str(ToyKeyExchange.ServerValue.Span)];
		byte[] exchangeHash = KexPeer.ExchangeHash(HashAlgorithmName.SHA256, session, init, sutIsServer: true, fields, secret);
		Assert.Equal(exchangeHash, Assert.Single(signer.Signed));
		KexPeer.AssertKeys(log, sutIsServer: true, HashAlgorithmName.SHA256, secret, exchangeHash);
	}

	[Theory]
	[InlineData(32, 0)]
	[InlineData(31, 1)]
	[Trait("Case", "TC-KEX-038")]
	public async Task PlugInSecret_ThatTheMethodRefuses_FailsTheExchange(int length, byte value)
	{
		SshException exception = await AssertAbortsAsync(
			new ToyKeyExchange("raw@goldbull.test") { RawSecret = [.. Enumerable.Repeat(value, length)], RequiredSecretLength = 32 },
			SshDisconnectReason.KeyExchangeFailed,
			cause: null);

		Assert.Equal("The method refuses the secret.", exception.InnerException?.Message);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-KEX-039")]
	public Task PlugInAbort_UsesTheReasonTheMethodNames(bool namesProtocolError)
	{
		SshException failure = namesProtocolError
			? new SshException("The value is out of range.") { DisconnectReason = SshDisconnectReason.ProtocolError }
			: new SshException("The group is too small.");

		return AssertAbortsAsync(
			new ToyKeyExchange("abort@goldbull.test") { Failure = failure },
			namesProtocolError ? SshDisconnectReason.ProtocolError : SshDisconnectReason.KeyExchangeFailed,
			failure);
	}

	[Fact]
	[Trait("Case", "TC-KEX-040")]
	public Task PlugInMethodThatThrows_FailsTheExchangeAndKeepsTheCause()
	{
		InvalidOperationException failure = new("The handler failed.");

		return AssertAbortsAsync(new ToyKeyExchange("throws@goldbull.test") { Failure = failure }, SshDisconnectReason.KeyExchangeFailed, failure);
	}

	private static (SshEcdhKeyExchange Method, string Name, ECCurve Curve, HashAlgorithmName Hash) Curve(int curve) => curve switch
	{
		256 => (SshEcdhKeyExchange.NistP256, SshKeyExchangeNames.ECDH_SHA2_NISTP256, ECCurve.NamedCurves.nistP256, HashAlgorithmName.SHA256),
		384 => (SshEcdhKeyExchange.NistP384, SshKeyExchangeNames.ECDH_SHA2_NISTP384, ECCurve.NamedCurves.nistP384, HashAlgorithmName.SHA384),
		_ => (SshEcdhKeyExchange.NistP521, SshKeyExchangeNames.ECDH_SHA2_NISTP521, ECCurve.NamedCurves.nistP521, HashAlgorithmName.SHA512),
	};

	private static byte[] ClientPoint(byte[] point) =>
		new PeerDataWriter().WriteByte(ToyKeyExchange.CLIENT_MESSAGE).WriteString(point).ToArray();

	private static byte[] Point(byte[] message)
	{
		PeerDataReader reader = new(message);
		reader.ReadByte();

		return reader.ReadString().ToArray();
	}

	private static async Task FinishAsync(PeerSession session)
	{
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
	}

	/// <summary>Runs the exchange as the client of a server under test.</summary>
	private static async Task<(byte[] Hash, byte[] Secret)> RunAsClientAsync(
		PeerSession session,
		PeerKexInit init,
		ECDiffieHellman ephemeral,
		byte[] hostKeyBlob,
		HashAlgorithmName hash)
	{
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		byte[] point = KexPeer.Point(ephemeral);
		await session.SendAsync(ClientPoint(point));
		PeerDataReader reply = new(await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE));
		reply.ReadByte();
		byte[] sentHostKey = reply.ReadString().ToArray();
		byte[] serverPoint = reply.ReadString().ToArray();
		Assert.NotEmpty(reply.ReadString().ToArray());
		Assert.Equal(0, reply.Remaining);
		Assert.Equal(hostKeyBlob, sentHostKey);
		Assert.Equal(4, serverPoint[0]);
		Assert.Equal(point.Length, serverPoint.Length);

		byte[] secret = KexPeer.Mpint(KexPeer.Agree(ephemeral, serverPoint));
		byte[] fields = [.. KexPeer.Str(hostKeyBlob), .. KexPeer.Str(point), .. KexPeer.Str(serverPoint)];
		byte[] exchangeHash = KexPeer.ExchangeHash(hash, session, init, sutIsServer: true, fields, secret);
		await FinishAsync(session);

		return (exchangeHash, secret);
	}

	/// <summary>Replies as the server of a client under test.</summary>
	private static async Task<(byte[] Hash, byte[] Secret)> ReplyAsync(
		PeerSession session,
		PeerKexInit init,
		ECDiffieHellman ephemeral,
		byte[] clientPoint,
		EcdsaHostKey hostKey,
		HashAlgorithmName hash)
	{
		Assert.Equal(4, clientPoint[0]);
		byte[] point = KexPeer.Point(ephemeral);
		byte[] blob = hostKey.PublicKey.Blob.ToArray();
		byte[] secret = KexPeer.Mpint(KexPeer.Agree(ephemeral, clientPoint));
		byte[] fields = [.. KexPeer.Str(blob), .. KexPeer.Str(clientPoint), .. KexPeer.Str(point)];
		byte[] exchangeHash = KexPeer.ExchangeHash(hash, session, init, sutIsServer: false, fields, secret);
		await session.SendAsync(new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(blob)
			.WriteString(point)
			.WriteString(hostKey.Sign(exchangeHash))
			.ToArray());

		return (exchangeHash, secret);
	}

	private static async Task AssertPointRefusedAsync(SshEcdhKeyExchange method, string name, byte[] point)
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		Task<SshTransport> transport = session.StartServer(KexPeer.Server(method, log));
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(KexPeer.Init(name));
		await session.SendAsync(ClientPoint(point));

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Equal("The public point of the peer is not a valid uncompressed point of the curve.", exception.Message);
		Assert.Empty(log.Keys);
	}

	private static SshServerTransportOptions Plugged(ToyKeyExchange method, CryptoLog log) => KexPeer.Server(method, log);

	private static async Task<SshException> AssertAbortsAsync(ToyKeyExchange method, SshDisconnectReason reason, Exception? cause)
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartServer(Plugged(method, new CryptoLog()));
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(KexPeer.Init(method.Name));
		await session.SendAsync(PeerSession.ClientMessage());

		await session.ExpectDisconnectAsync(reason);
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);

		if (cause is not null)
		{
			Assert.Same(cause, exception == cause ? exception : exception.InnerException);
		}

		return exception;
	}
}
