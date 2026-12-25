// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>The hybrid methods of ML-KEM and elliptic curve Diffie-Hellman (RFC 10042 section 2).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HybridExchangeTests
{
	private const string NO_MLKEM = "The platform has no ML-KEM.";

	// Every refusal here has the same reason code, so the tests tell them apart by what the caller gets.
	private const string INIT_LENGTH = "The keys of the client have another length.";
	private const string REPLY_LENGTH = "The reply of the server has another length.";
	private const string KEY_REFUSED = "The encapsulation key of the client was refused.";
	private const string POINT_REFUSED = "The public point of the peer is not a valid uncompressed point of the curve.";

	[Theory]
	[InlineData(768)]
	[InlineData(1024)]
	[Trait("Case", "TC-KEX-019")]
	[Trait("Case", "TC-KEX-020")]
	[Trait("Case", "TC-KEX-027")]
	public async Task Server_AnswersWithCiphertextAndPoint(int size)
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);
		Method method = Method.Of(size);
		await using PeerSession session = new();
		CryptoLog log = new();
		ToySigner signer = new(TestRegistry.HOST_KEY);
		Task<SshTransport> transport = session.StartServer(KexPeer.Server(method.Algorithm, log, signer));
		PeerKexInit init = KexPeer.Init(method.Name);
		using Client client = new(method);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		await session.SendAsync(Message(ToyKeyExchange.CLIENT_MESSAGE, client.Init));

		PeerDataReader reply = new(await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE));
		reply.ReadByte();
		byte[] blob = reply.ReadString().ToArray();
		byte[] answer = reply.ReadString().ToArray();
		Assert.NotEmpty(reply.ReadString().ToArray());
		Assert.Equal(0, reply.Remaining);
		Assert.Equal(method.ReplyLength, answer.Length);
		byte[] secret = KexPeer.Str(client.Secret(answer));
		byte[] exchangeHash = Hash(session, init, sutIsServer: true, method, blob, client.Init, answer, secret);
		await FinishAsync(session);
		await using SshTransport connected = await transport;

		Assert.Equal(exchangeHash, Assert.Single(signer.Signed));
		KexPeer.AssertKeys(log, sutIsServer: true, method.HashName, secret, exchangeHash);
	}

	[Theory]
	[InlineData(768)]
	[InlineData(1024)]
	[Trait("Case", "TC-KEX-019")]
	[Trait("Case", "TC-KEX-020")]
	[Trait("Case", "TC-KEX-027")]
	public async Task Client_SendsBothPublicKeys_AndDerivesWithTheSecretAsAString(int size)
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);
		Method method = Method.Of(size);
		await using PeerSession session = new();
		CryptoLog log = new();
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = session.StartClient(KexPeer.Client(method.Algorithm, log, SshEcdsaAlgorithm.NistP256));
		PeerKexInit init = KexPeer.Init(method.Name, EcdsaHostKey.ALGORITHM);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		byte[] clientInit = Field(await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE));
		Assert.Equal(method.InitLength, clientInit.Length);

		(byte[] answer, byte[] secret) = Answer(method, clientInit);
		byte[] exchangeHash = await ReplyAsync(session, init, method, hostKey, clientInit, answer, secret);
		await FinishAsync(session);
		await using SshTransport connected = await transport;

		KexPeer.AssertKeys(log, sutIsServer: false, method.HashName, secret, exchangeHash);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(1)]
	[InlineData(-1249)]
	[Trait("Case", "TC-KEX-021")]
	public async Task InitOfAnotherLength_FailsBeforeAnythingIsSigned(int difference)
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);
		Method method = Method.Of(768);
		using Client client = new(method);
		byte[] init = new byte[method.InitLength + difference];
		client.Init.AsSpan(0, Math.Min(init.Length, client.Init.Length)).CopyTo(init);

		await AssertServerRefusesAsync(method, init, INIT_LENGTH);
	}

	[Theory]
	[InlineData(768)]
	[InlineData(1024)]
	[Trait("Case", "TC-KEX-022")]
	public async Task EncapsulationKeyThatFailsItsCheck_FailsTheExchange(int size)
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);
		Method method = Method.Of(size);
		using Client client = new(method);
		byte[] init = client.Init;

		// The first 12-bit coefficient becomes 4095, which is not below 3329.
		init[0] = 0xff;
		init[1] |= 0x0f;

		await AssertServerRefusesAsync(method, init, KEY_REFUSED);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(1)]
	[InlineData(-1153)]
	[Trait("Case", "TC-KEX-023")]
	public async Task ReplyOfAnotherLength_FailsTheExchange(int difference)
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);
		Method method = Method.Of(768);

		await AssertClientRefusesAsync(
			method,
			answer =>
			{
				byte[] other = new byte[answer.Length + difference];
				answer.AsSpan(0, Math.Min(other.Length, answer.Length)).CopyTo(other);

				return other;
			},
			REPLY_LENGTH);
	}

	[Theory]
	[InlineData(768)]
	[InlineData(1024)]
	[Trait("Case", "TC-KEX-024")]
	public async Task AlteredCiphertext_FailsTheExchange(int size)
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);

		// ML-KEM does not say that a ciphertext was altered, it gives another secret: the hash then differs from the signed one.
		await AssertClientRefusesAsync(
			Method.Of(size),
			static answer => [(byte)(answer[0] ^ 1), .. answer.AsSpan(1)],
			"The signature of the server is not valid.");
	}

	[Theory]
	[InlineData(768, "off")]
	[InlineData(768, "compressed")]
	[InlineData(768, "short")]
	[InlineData(1024, "off")]
	[InlineData(1024, "compressed")]
	[InlineData(1024, "short")]
	[Trait("Case", "TC-KEX-025")]
	public async Task InvalidCurvePart_FailsTheExchange(int size, string kind)
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);
		Method method = Method.Of(size);
		using Client client = new(method);
		byte[] point = client.Init[method.KeyLength..];
		byte[] wrong = kind == "compressed" ? [2, .. point.AsSpan(1, (point.Length - 1) / 2)] : InvalidPoints.Of(kind, point);

		// A point of another length is refused with the whole value, before the point is read.
		await AssertServerRefusesAsync(
			method,
			[.. client.Init.AsSpan(0, method.KeyLength), .. wrong],
			wrong.Length == point.Length ? POINT_REFUSED : INIT_LENGTH);
	}

	[Theory]
	[InlineData(768, 32)]
	[InlineData(1024, 48)]
	[Trait("Case", "TC-KEX-026")]
	public void Secrets_AreHashedAtTheirFullLength(int size, int length)
	{
		Method method = Method.Of(size);
		byte[] postQuantum = [.. Enumerable.Repeat((byte)0x11, 32)];
		byte[] classical = [0, .. Enumerable.Repeat((byte)0x22, length - 1)];

		byte[] secret = method.Algorithm.CombineSecrets(postQuantum, classical);

		Assert.Equal(KexPeer.Hash(method.HashName, [.. postQuantum, .. classical]), secret);
	}

	[Fact]
	[Trait("Case", "TC-KEX-028")]
	public async Task HybridKeys_AreFreshForEveryExchange()
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);
		Method method = Method.Of(768);
		List<string> inits = [];
		List<string> answers = [];
		using Client client = new(method);

		for (int connection = 0; connection < 2; connection++)
		{
			await using PeerSession sent = new();
			_ = sent.StartClient(KexPeer.Client(method.Algorithm, new CryptoLog()));
			await sent.ExchangeIdentificationAsync();
			await sent.ExchangeKexInitAsync(KexPeer.Init(method.Name));
			inits.Add(Convert.ToHexString(Field(await sent.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE))));

			await using PeerSession received = new();
			_ = received.StartServer(KexPeer.Server(method.Algorithm, new CryptoLog()));
			await received.ExchangeIdentificationAsync();

			for (int exchange = 0; exchange <= connection; exchange++)
			{
				await received.ExchangeKexInitAsync(KexPeer.Init(method.Name));
				await received.SendAsync(Message(ToyKeyExchange.CLIENT_MESSAGE, client.Init));
				PeerDataReader reply = new(await received.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE));
				reply.ReadByte();
				reply.ReadString();
				answers.Add(Convert.ToHexString(reply.ReadString().Span));
				await FinishAsync(received);
			}
		}

		Assert.Equal(2, inits.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(3, answers.Distinct(StringComparer.Ordinal).Count());
	}

	private static byte[] Message(byte number, byte[] field) => new PeerDataWriter().WriteByte(number).WriteString(field).ToArray();

	private static byte[] Field(byte[] message)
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

	private static byte[] Hash(
		PeerSession session,
		PeerKexInit init,
		bool sutIsServer,
		Method method,
		byte[] blob,
		byte[] clientInit,
		byte[] answer,
		byte[] secret) =>
		KexPeer.ExchangeHash(
			method.HashName,
			session,
			init,
			sutIsServer,
			[.. KexPeer.Str(blob), .. KexPeer.Str(clientInit), .. KexPeer.Str(answer)],
			secret);

	/// <summary>Encapsulates and agrees as a server does, and returns the reply string and K as a string.</summary>
	private static (byte[] Answer, byte[] Secret) Answer(Method method, byte[] clientInit)
	{
		using MLKem key = MLKem.ImportEncapsulationKey(method.KemAlgorithm, clientInit[..method.KeyLength]);
		key.Encapsulate(out byte[] ciphertext, out byte[] postQuantum);
		using ECDiffieHellman ephemeral = ECDiffieHellman.Create(method.Curve);
		byte[] classical = KexPeer.Agree(ephemeral, clientInit.AsSpan(method.KeyLength));

		return ([.. ciphertext, .. KexPeer.Point(ephemeral)], KexPeer.Str(KexPeer.Hash(method.HashName, [.. postQuantum, .. classical])));
	}

	private static async Task<byte[]> ReplyAsync(
		PeerSession session,
		PeerKexInit init,
		Method method,
		EcdsaHostKey hostKey,
		byte[] clientInit,
		byte[] answer,
		byte[] secret)
	{
		byte[] blob = hostKey.PublicKey.Blob.ToArray();
		byte[] exchangeHash = Hash(session, init, sutIsServer: false, method, blob, clientInit, answer, secret);
		await session.SendAsync(new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(blob)
			.WriteString(answer)
			.WriteString(hostKey.Sign(exchangeHash))
			.ToArray());

		return exchangeHash;
	}

	private static async Task AssertServerRefusesAsync(Method method, byte[] init, string cause)
	{
		await using PeerSession session = new();
		ToySigner signer = new(TestRegistry.HOST_KEY);
		Task<SshTransport> transport = session.StartServer(KexPeer.Server(method.Algorithm, new CryptoLog(), signer));
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(KexPeer.Init(method.Name));
		await session.SendAsync(Message(ToyKeyExchange.CLIENT_MESSAGE, init));

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Equal(cause, exception.Message);
		Assert.Empty(signer.Signed);
	}

	private static async Task AssertClientRefusesAsync(Method method, Func<byte[], byte[]> alter, string cause)
	{
		await using PeerSession session = new();
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = session.StartClient(KexPeer.Client(method.Algorithm, new CryptoLog(), SshEcdsaAlgorithm.NistP256));
		PeerKexInit init = KexPeer.Init(method.Name, EcdsaHostKey.ALGORITHM);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		byte[] clientInit = Field(await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE));
		(byte[] answer, byte[] secret) = Answer(method, clientInit);
		byte[] altered = alter(answer);

		// Signed over what is sent, so that the signature is not what gives the change away.
		byte[] exchangeHash = Hash(session, init, sutIsServer: false, method, hostKey.PublicKey.Blob.ToArray(), clientInit, altered, secret);

		await session.SendAsync(new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(hostKey.PublicKey.Blob.Span)
			.WriteString(altered)
			.WriteString(hostKey.Sign(exchangeHash))
			.ToArray());

		PeerDataReader disconnect = new(await session.ExpectAsync(SshMessageNumbers.DISCONNECT));
		disconnect.ReadByte();
		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, disconnect.ReadUInt32());
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Equal(cause, exception.Message);
	}

	/// <summary>One hybrid method with the sizes of RFC 10042 section 2.1.</summary>
	private sealed record Method(
		SshHybridKeyExchange Algorithm,
		string Name,
		MLKemAlgorithm KemAlgorithm,
		ECCurve Curve,
		HashAlgorithmName HashName,
		int KeyLength,
		int InitLength,
		int ReplyLength)
	{
		public static Method Of(int size) => size == 768
			? new(SshHybridKeyExchange.MlKem768NistP256, SshKeyExchangeNames.MLKEM768_NISTP256_SHA256, MLKemAlgorithm.MLKem768, ECCurve.NamedCurves.nistP256, HashAlgorithmName.SHA256, 1184, 1249, 1153)
			: new(SshHybridKeyExchange.MlKem1024NistP384, SshKeyExchangeNames.MLKEM1024_NISTP384_SHA384, MLKemAlgorithm.MLKem1024, ECCurve.NamedCurves.nistP384, HashAlgorithmName.SHA384, 1568, 1665, 1665);
	}

	/// <summary>The peer's two key pairs as a client.</summary>
	private sealed class Client : IDisposable
	{
		private readonly MLKem _kem;
		private readonly ECDiffieHellman _ephemeral;

		public Client(Method method)
		{
			_kem = MLKem.GenerateKey(method.KemAlgorithm);
			_ephemeral = ECDiffieHellman.Create(method.Curve);
			Init = [.. _kem.ExportEncapsulationKey(), .. KexPeer.Point(_ephemeral)];
			Hash = method.HashName;
			CiphertextLength = method.KemAlgorithm.CiphertextSizeInBytes;
		}

		public byte[] Init { get; }

		private HashAlgorithmName Hash { get; }

		private int CiphertextLength { get; }

		public byte[] Secret(byte[] answer)
		{
			byte[] postQuantum = _kem.Decapsulate(answer[..CiphertextLength]);
			byte[] classical = KexPeer.Agree(_ephemeral, answer.AsSpan(CiphertextLength));

			return KexPeer.Hash(Hash, [.. postQuantum, .. classical]);
		}

		public void Dispose()
		{
			_kem.Dispose();
			_ephemeral.Dispose();
		}
	}
}
