// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>The RSA key exchange of RFC 4432 sections 3 to 6 and 8.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RsaExchangeTests
{
	private const string NAME = "rsa2048-sha256";
	private const byte PUBLIC_KEY = 30;
	private const byte SECRET = 31;
	private const byte DONE = 32;
	private const string DECRYPTION_FAILED = "The shared secret could not be decrypted.";

	// KLEN - 2 * HLEN - 49 for a 2048-bit key and SHA-256.
	private const int SECRET_BITS = 2048 - (2 * 256) - 49;

	[Fact]
	[Trait("Case", "TC-KEX-029")]
	public async Task Method_IsOffByDefault()
	{
		ServiceCollection services = new();
		services.AddSsh();
		using ServiceProvider provider = services.BuildServiceProvider();
		ISshRegistry registry = TestHost.Registry(provider);
		Assert.DoesNotContain(NAME, registry.KeyExchanges.Names);

		await using PeerSession session = new();
		using EcdsaHostKey hostKey = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry = registry;
		options.HostKeys = [hostKey];
		Task<SshTransport> transport = session.StartServer(options);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(KexPeer.Init(NAME, EcdsaHostKey.ALGORITHM) with
		{
			CipherClientToServer = [SshCipherNames.AES128_CTR],
			CipherServerToClient = [SshCipherNames.AES128_CTR],
			MacClientToServer = [SshMacNames.HMAC_SHA2_256],
			MacServerToClient = [SshMacNames.HMAC_SHA2_256],
		});

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		SshNegotiationException exception = await Assert.ThrowsAsync<SshNegotiationException>(() => transport);
		Assert.Equal(SshAlgorithmCategory.KeyExchange, exception.Category);
	}

	[Fact]
	[Trait("Case", "TC-KEX-030")]
	public async Task Exchange_SendsKeyThenDone_AndHashesEveryValue()
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		ToySigner signer = new(TestRegistry.HOST_KEY);
		Task<SshTransport> transport = session.StartServer(KexPeer.Server(new SshRsaKeyExchange(), log, signer));
		PeerKexInit init = KexPeer.Init(NAME);
		(byte[] blob, byte[] transient, RSA key) = await ReadPublicKeyAsync(session, init);
		using RSA owned = key;
		byte[] secret = KexPeer.Mpint(RandomNumberGenerator.GetBytes(SECRET_BITS / 8));
		byte[] encrypted = key.Encrypt(secret, RSAEncryptionPadding.OaepSHA256);
		await session.SendAsync(new PeerDataWriter().WriteByte(SECRET).WriteString(encrypted).ToArray());

		PeerDataReader done = new(await session.ExpectAsync(DONE));
		done.ReadByte();
		Assert.NotEmpty(done.ReadString().ToArray());
		Assert.Equal(0, done.Remaining);
		byte[] fields = [.. KexPeer.Str(blob), .. KexPeer.Str(transient), .. KexPeer.Str(encrypted)];
		byte[] exchangeHash = KexPeer.ExchangeHash(HashAlgorithmName.SHA256, session, init, sutIsServer: true, fields, secret);
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		await using SshTransport connected = await transport;

		Assert.Equal(exchangeHash, Assert.Single(signer.Signed));
		KexPeer.AssertKeys(log, sutIsServer: true, HashAlgorithmName.SHA256, secret, exchangeHash);
	}

	[Theory]
	[InlineData(2047, "ssh-rsa", false)]
	[InlineData(2048, "other@goldbull.test", false)]
	[InlineData(2048, "ssh-rsa", true)]
	[InlineData(4096, "ssh-rsa", true)]
	[Trait("Case", "TC-KEX-031")]
	public async Task TransientKey_HasAtLeast2048BitsAndTheRsaType(int bits, string type, bool accepted)
	{
		using RSA key = RSA.Create(accepted ? bits : 2048);

		// A refused key is never used, so its modulus only has to have the length.
		BigInteger modulus = accepted
			? new BigInteger(key.ExportParameters(includePrivateParameters: false).Modulus, isUnsigned: true, isBigEndian: true)
			: (BigInteger.One << (bits - 1)) + 1;

		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartClient(KexPeer.Client(new SshRsaKeyExchange(), new CryptoLog()));
		await SendPublicKeyAsync(session, Blob(type, modulus));

		if (accepted)
		{
			await session.ExpectAsync(SECRET);
		}
		else
		{
			await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
			SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
			Assert.Equal("The transient key is not an RSA key of 2048 to 16384 bits.", exception.Message);
		}
	}

	[Fact]
	[Trait("Case", "TC-KEX-032")]
	public async Task ClientSecret_IsInRangeAndUsesOaepWithSha256()
	{
		using RSA key = RSA.Create(2048);
		await using PeerSession session = new();
		_ = session.StartClient(KexPeer.Client(new SshRsaKeyExchange(), new CryptoLog()));
		await SendPublicKeyAsync(session, Blob("ssh-rsa", new BigInteger(key.ExportParameters(includePrivateParameters: false).Modulus, isUnsigned: true, isBigEndian: true)));

		PeerDataReader message = new(await session.ExpectAsync(SECRET));
		message.ReadByte();
		PeerDataReader plain = new(key.Decrypt(message.ReadString().ToArray(), RSAEncryptionPadding.OaepSHA256));
		BigInteger secret = new(plain.ReadString().Span, isUnsigned: false, isBigEndian: true);

		Assert.Equal(0, plain.Remaining);
		Assert.True(secret >= 0 && secret < BigInteger.One << SECRET_BITS);
	}

	// With a modulus of 2054 bits the padding has room for numbers above 2^(KLEN - 2 * HLEN - 49), here 2^1493.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-KEX-032")]
	public async Task DecryptedSecret_MustBeInItsRange(bool above)
	{
		byte[] pkcs8 = Convert.FromBase64String(KeyFixtures.RSA_2054_PKCS8);
		using RSA key = RSA.Create();
		key.ImportPkcs8PrivateKey(pkcs8, out _);
		await using PeerSession session = new();
		SshRsaKeyExchange method = new() { TransientKeySource = () => [.. pkcs8] };
		Task<SshTransport> transport = session.StartServer(KexPeer.Server(method, new CryptoLog()));
		(_, _, RSA announced) = await ReadPublicKeyAsync(session, KexPeer.Init(NAME));
		announced.Dispose();
		BigInteger secret = (BigInteger.One << 1493) - (above ? 0 : 1);
		byte[] encrypted = key.Encrypt(new PeerDataWriter().WriteMpint(secret).ToArray(), RSAEncryptionPadding.OaepSHA256);
		await session.SendAsync(new PeerDataWriter().WriteByte(SECRET).WriteString(encrypted).ToArray());

		if (!above)
		{
			await session.ExpectAsync(DONE);

			return;
		}

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Equal(DECRYPTION_FAILED, exception.Message);
	}

	[Fact]
	[Trait("Case", "TC-KEX-033")]
	public async Task DecryptionFailure_LooksTheSameForEveryCause()
	{
		List<string> descriptions = [];

		for (int cause = 0; cause < 6; cause++)
		{
			await using PeerSession session = new();
			Task<SshTransport> transport = session.StartServer(KexPeer.Server(new SshRsaKeyExchange(), new CryptoLog()));
			(_, _, RSA key) = await ReadPublicKeyAsync(session, KexPeer.Init(NAME));
			using RSA owned = key;
			byte[] encrypted = cause switch
			{
				0 => [0, .. RandomNumberGenerator.GetBytes(255)],
				1 => RandomNumberGenerator.GetBytes(255),
				2 => key.Encrypt("not an mpint"u8.ToArray(), RSAEncryptionPadding.OaepSHA256),
				3 => key.Encrypt((byte[])[.. KexPeer.Mpint([1]), 0], RSAEncryptionPadding.OaepSHA256),

				// A negative number, and one with a leading zero it does not need.
				4 => key.Encrypt(KexPeer.Str([0x80]), RSAEncryptionPadding.OaepSHA256),
				_ => key.Encrypt(KexPeer.Str([0, 1]), RSAEncryptionPadding.OaepSHA256),
			};
			await session.SendAsync(new PeerDataWriter().WriteByte(SECRET).WriteString(encrypted).ToArray());

			PeerDataReader disconnect = new(await session.ExpectAsync(SshMessageNumbers.DISCONNECT));
			disconnect.ReadByte();
			Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, disconnect.ReadUInt32());
			descriptions.Add(disconnect.ReadText());
			SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
			Assert.Equal(DECRYPTION_FAILED, exception.Message);
		}

		Assert.Single(descriptions.Distinct(StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-KEX-034")]
	public void HostKeyAsTheTransientKey_IsRefusedAtStart()
	{
		using RSA key = RSA.Create(2048);
		byte[] blob = Blob("ssh-rsa", new BigInteger(key.ExportParameters(includePrivateParameters: false).Modulus, isUnsigned: true, isBigEndian: true));
		SshRsaKeyExchange reused = new() { TransientKeySource = key.ExportPkcs8PrivateKey };
		SshServerTransportOptions Options(SshRsaKeyExchange method)
		{
			SshServerTransportOptions options = KexPeer.Server(method, new CryptoLog(), new ToyRsaHostKey(blob));
			options.Registry.PublicKeyAlgorithms.Add(SshRsaAlgorithm.Sha256);

			return options;
		}

		// The same host key is accepted when the transient key is another one.
		Options(new SshRsaKeyExchange()).Validate();
		ArgumentException exception = Assert.Throws<ArgumentException>(Options(reused).Validate);
		Assert.Equal("A transient key of rsa2048-sha256 cannot also be a host key.", exception.Message);
	}

	[Fact]
	[Trait("Case", "TC-KEX-034")]
	public async Task TransientKey_IsNewForEveryExchange()
	{
		await using PeerSession session = new();
		Task<SshTransport> transport = session.StartServer(KexPeer.Server(new SshRsaKeyExchange(), new CryptoLog()));
		List<string> keys = [];
		await session.ExchangeIdentificationAsync();

		for (int exchange = 0; exchange < 2; exchange++)
		{
			await session.ExchangeKexInitAsync(KexPeer.Init(NAME));
			(_, byte[] transient, RSA key) = await ReadKeyMessageAsync(session);
			using RSA owned = key;
			keys.Add(Convert.ToHexString(transient));
			byte[] encrypted = key.Encrypt(KexPeer.Mpint([1, 2, 3]), RSAEncryptionPadding.OaepSHA256);
			await session.SendAsync(new PeerDataWriter().WriteByte(SECRET).WriteString(encrypted).ToArray());
			await session.ExpectAsync(DONE);
			await session.SendAsync([SshMessageNumbers.NEWKEYS]);
			await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		}

		await using SshTransport connected = await transport;
		Assert.NotEqual(keys[0], keys[1]);
	}

	[Fact]
	[Trait("Case", "TC-KEX-030")]
	public async Task Client_VerifiesTheSignatureAndDerivesTheKeys()
	{
		await using PeerSession session = new();
		CryptoLog log = new();
		using RSA key = RSA.Create(2048);
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = session.StartClient(KexPeer.Client(new SshRsaKeyExchange(), log, SshEcdsaAlgorithm.NistP256));
		PeerKexInit init = KexPeer.Init(NAME, EcdsaHostKey.ALGORITHM);
		byte[] blob = hostKey.PublicKey.Blob.ToArray();
		byte[] transient = Blob("ssh-rsa", new BigInteger(key.ExportParameters(includePrivateParameters: false).Modulus, isUnsigned: true, isBigEndian: true));
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		await session.SendAsync(new PeerDataWriter().WriteByte(PUBLIC_KEY).WriteString(blob).WriteString(transient).ToArray());

		PeerDataReader message = new(await session.ExpectAsync(SECRET));
		message.ReadByte();
		byte[] encrypted = message.ReadString().ToArray();
		byte[] secret = key.Decrypt(encrypted, RSAEncryptionPadding.OaepSHA256);
		byte[] fields = [.. KexPeer.Str(blob), .. KexPeer.Str(transient), .. KexPeer.Str(encrypted)];
		byte[] exchangeHash = KexPeer.ExchangeHash(HashAlgorithmName.SHA256, session, init, sutIsServer: false, fields, secret);
		await session.SendAsync(new PeerDataWriter().WriteByte(DONE).WriteString(hostKey.Sign(exchangeHash)).ToArray());
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		await using SshTransport connected = await transport;

		KexPeer.AssertKeys(log, sutIsServer: false, HashAlgorithmName.SHA256, secret, exchangeHash);
	}

	[Fact]
	[Trait("Case", "TC-KEX-031")]
	public void TransientKeyBelow2048Bits_IsRefusedAtStart()
	{
		using RSA key = RSA.Create(1024);
		SshRsaKeyExchange method = new() { TransientKeySource = key.ExportPkcs8PrivateKey };

		ArgumentException exception = Assert.Throws<ArgumentException>(KexPeer.Server(method, new CryptoLog()).Validate);
		Assert.Equal("The source of transient keys gives no RSA private key of at least 2048 bits.", exception.Message);
	}

	// The source is asked for every exchange, so what it gave at the start says nothing about what it gives later.
	[Fact]
	[Trait("Case", "TC-KEX-034")]
	public async Task HostKeyHandedOutLater_FailsTheExchange()
	{
		using RSA hostKey = RSA.Create(2048);
		using RSA other = RSA.Create(2048);
		byte[] blob = Blob("ssh-rsa", new BigInteger(hostKey.ExportParameters(includePrivateParameters: false).Modulus, isUnsigned: true, isBigEndian: true));
		bool started = false;
		SshRsaKeyExchange method = new()
		{
			TransientKeySource = () =>
			{
				byte[] key = (started ? hostKey : other).ExportPkcs8PrivateKey();
				started = true;

				return key;
			},
		};
		await using PeerSession session = new();
		SshServerTransportOptions options = KexPeer.Server(method, new CryptoLog(), new ToyRsaHostKey(blob));
		options.Registry.PublicKeyAlgorithms.Add(SshRsaAlgorithm.Sha256);
		Task<SshTransport> transport = session.StartServer(options);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(KexPeer.Init(NAME, SshPublicKeyAlgorithmNames.RSA_SHA2_256));

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Equal("The transient key is the host key.", exception.Message);
	}

	[Fact]
	[Trait("Case", "TC-KEX-035")]
	public void WeakMethods_AreNotRegisteredUnderAnyName()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope => scope.AddKeyExchange(TestHost.OWNER, new SshRsaKeyExchange()));
		using ServiceProvider provider = services.BuildServiceProvider();

		IReadOnlyList<string> names = TestHost.Registry(provider).KeyExchanges.Names;

		Assert.Contains(NAME, names);
		Assert.DoesNotContain("rsa1024-sha1", names);
		Assert.DoesNotContain("diffie-hellman-group1-sha1", names);
		Assert.DoesNotContain("diffie-hellman-group14-sha1", names);
	}

	private static byte[] Blob(string type, BigInteger modulus) =>
		new PeerDataWriter().WriteString(type).WriteMpint(65537).WriteMpint(modulus).ToArray();

	private static async Task SendPublicKeyAsync(PeerSession session, byte[] transient)
	{
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(KexPeer.Init(NAME));
		await session.SendAsync(new PeerDataWriter()
			.WriteByte(PUBLIC_KEY)
			.WriteString(ToySigner.Blob(TestRegistry.HOST_KEY, "first"))
			.WriteString(transient)
			.ToArray());
	}

	private static async Task<(byte[] HostKey, byte[] Transient, RSA Key)> ReadPublicKeyAsync(PeerSession session, PeerKexInit init)
	{
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);

		return await ReadKeyMessageAsync(session);
	}

	/// <summary>Reads SSH_MSG_KEXRSA_PUBKEY and imports the transient key.</summary>
	private static async Task<(byte[] HostKey, byte[] Transient, RSA Key)> ReadKeyMessageAsync(PeerSession session)
	{
		PeerDataReader message = new(await session.ExpectAsync(PUBLIC_KEY));
		message.ReadByte();
		byte[] hostKey = message.ReadString().ToArray();
		byte[] transient = message.ReadString().ToArray();
		PeerDataReader blob = new(transient);
		Assert.Equal("ssh-rsa", blob.ReadText());
		ReadOnlyMemory<byte> exponent = blob.ReadString();
		ReadOnlyMemory<byte> modulus = blob.ReadString();
		RSA key = RSA.Create(new RSAParameters { Exponent = exponent.Span.TrimStart((byte)0).ToArray(), Modulus = modulus.Span.TrimStart((byte)0).ToArray() });

		return (hostKey, transient, key);
	}

	/// <summary>A host key with the blob of an RSA key; only its public half is looked at.</summary>
	private sealed class ToyRsaHostKey(byte[] blob) : ISshSigner
	{
		public SshPublicKey PublicKey { get; } = new() { KeyType = "ssh-rsa", Blob = blob };

		public IReadOnlyList<string> Algorithms { get; } = [SshPublicKeyAlgorithmNames.RSA_SHA2_256];

		public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ReadOnlyMemory<byte>>(new byte[256]);
	}
}
