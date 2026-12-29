// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH004 // The AES-GCM draft names are experimental.

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>AES-GCM as SSH uses it (RFC 5647 sections 4 to 7).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AesGcmTests
{
	private static readonly byte[] _key = [.. Enumerable.Range(1, 32).Select(static value => (byte)value)];
	private static readonly byte[] _iv = [.. Enumerable.Range(64, 12).Select(static value => (byte)value)];

	[Theory]
	[InlineData(128)]
	[InlineData(256)]
	[Trait("Case", "TC-CIPHER-016")]
	public async Task PacketLayout_HasAClearLengthAndAFullTag(int size) =>
		await AssertLayoutAsync(size == 128 ? SshAesGcmCipher.AeadAes128 : SshAesGcmCipher.AeadAes256, size / 8);

	// The names of draft-miller-sshm-aes-gcm-01 section 2 carry the cipher of RFC 5647, without its negotiation.
	[Theory]
	[InlineData(128)]
	[InlineData(256)]
	[Trait("Case", "TC-CIPHER-016")]
	public async Task DraftNames_HaveTheSameLayout(int size)
	{
		SshAesGcmCipher cipher = size == 128 ? SshAesGcmCipher.Aes128 : SshAesGcmCipher.Aes256;

		Assert.Equal($"aes{size}-gcm", cipher.Name);
		Assert.Equal(SshCipherMacMode.Integrated, cipher.MacMode);
		await AssertLayoutAsync(cipher, size / 8);
	}

	// RFC 5647 sections 5 to 7: a 12-byte IV, a clear length outside the alignment and a tag of 16 bytes.
	[Theory]
	[InlineData(128)]
	[InlineData(256)]
	[Trait("Case", "TC-CIPHER-016")]
	public void Shape_IsThatOfRfc5647_AndOtherKeyOrIvLengthsAreRefused(int size)
	{
		SshAesGcmCipher cipher = size == 128 ? SshAesGcmCipher.AeadAes128 : SshAesGcmCipher.AeadAes256;

		Assert.Equal($"AEAD_AES_{size}_GCM", cipher.Name);
		Assert.Equal((size / 8, 12, 16, 16), (cipher.KeyLength, cipher.IvLength, cipher.BlockSize, cipher.TagLength));
		Assert.Equal((SshCipherMacMode.IntegratedSameName, SshPacketLengthEncoding.Clear), (cipher.MacMode, cipher.LengthEncoding));
		Assert.Equal((false, false, false), (cipher.AlignsLengthField, cipher.ExposesNextIv, cipher.RequiresStrictKeyExchange));
		Assert.Throws<ArgumentException>(() => cipher.CreateEncryptor(_key.AsSpan(0, (size / 8) - 8), _iv));
		Assert.Throws<ArgumentException>(() => cipher.CreateDecryptor(_key.AsSpan(0, size / 8), _iv.AsSpan(0, 11)));
	}

	[Theory]
	[InlineData(128)]
	[InlineData(256)]
	[Trait("Case", "TC-CIPHER-025")]
	public async Task PrivateNames_HaveTheSameLayout_AndNeedNoMac(int size)
	{
		SshAesGcmCipher cipher = size == 128 ? SshAesGcmCipher.Aes128PrivateName : SshAesGcmCipher.Aes256PrivateName;
		await AssertLayoutAsync(cipher, size / 8);
		string name = $"aes{size}-gcm@openssh.com";

		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Insert(0, cipher);
		PeerKexInit init = new()
		{
			CipherClientToServer = [name],
			CipherServerToClient = [name],
			MacClientToServer = ["none-in-common@goldbull.test"],
			MacServerToClient = ["none-in-common@goldbull.test"],
		};
		await using SshTransport transport = await session.ConnectServerAsync(options, init);

		Assert.Equal(name, transport.Algorithms?.CipherClientToServer);
		Assert.Null(transport.Algorithms?.MacClientToServer);
		Assert.Null(transport.Algorithms?.MacServerToClient);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-018")]
	public async Task KeysAndIvs_ComeFromTheExchange_AndNoMacIsUsed()
	{
		await using PeerSession session = new();
		ToySigner signer = new(TestRegistry.HOST_KEY);
		SshServerTransportOptions options = Server(signer);
		PeerKexInit init = Init();
		await using SshTransport transport = await session.ConnectServerAsync(options, init);
		byte[] secret = KexPeer.Str(ToyKeyExchange.SharedSecret.Span);
		byte[] hash = Hash(session, signer, init, session.SutKexInit, secret);
		using GcmPeer receive = Direction(secret, hash, hash, 'D', 'B');
		using GcmPeer send = Direction(secret, hash, hash, 'C', 'A');

		await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, new byte[] { 7 }), session.Token);
		Assert.Equal([SshMessageNumbers.GLOBAL_REQUEST, 7], await receive.ReadAsync(session));
		await send.SendAsync(session, [SshMessageNumbers.GLOBAL_REQUEST, 9]);

		Assert.Equal([9], (await transport.ReceiveAsync(session.Token)).Body.ToArray());

		// The AEAD name is negotiated as the MAC too (RFC 5647 section 5.1), yet the peer above has no MAC key.
		Assert.Equal(SshCipherNames.AEAD_AES_128_GCM, transport.Algorithms?.MacClientToServer);
		Assert.Equal(SshCipherNames.AEAD_AES_128_GCM, transport.Algorithms?.MacServerToClient);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-019")]
	public void InvocationCounter_WrapsWithoutTouchingTheFixedPart()
	{
		byte[] iv = [1, 2, 3, 4, .. Enumerable.Repeat((byte)0xff, 8)];
		using ISshPacketEncryptor encryptor = SshAesGcmCipher.AeadAes128.CreateEncryptor(_key.AsSpan(0, 16), iv);
		using GcmPeer peer = new(_key[..16], iv);

		for (int index = 0; index < 2; index++)
		{
			byte[] packet = [0, 0, 0, 16, 10, SshMessageNumbers.IGNORE, .. new byte[14]];
			byte[] tag = new byte[16];
			encryptor.Encrypt((uint)index, packet, tag);

			// The peer's counter goes from all ones to zero in the same eight bytes.
			Assert.Equal(SshMessageNumbers.IGNORE, peer.Open((byte[])[.. packet, .. tag])[0]);
		}
	}

	[Theory]
	[InlineData(3, 0x10, SshDisconnectReason.MacError)]
	[InlineData(9, 0x01, SshDisconnectReason.MacError)]
	[InlineData(-1, 0x01, SshDisconnectReason.MacError)]
	[InlineData(3, 0x01, SshDisconnectReason.ProtocolError)]
	[Trait("Case", "TC-CIPHER-020")]
	public async Task FlippedBit_ReleasesNothing(int index, int bit, SshDisconnectReason reason)
	{
		byte[] payload = [SshMessageNumbers.IGNORE, .. new byte[19]];
		byte[] wire = await PacketWire.WriteAsync(Protect, 0, payload, payload);

		// A negative index stands for the last byte of the first packet's tag.
		int lastOfTag = 4 + (int)BinaryPrimitives.ReadUInt32BigEndian(wire) + 16 - 1;
		wire[index < 0 ? lastOfTag : index] ^= (byte)bit;

		await PacketWire.RefusedAsync(PacketWire.Reader(wire, Unprotect), reason);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-021")]
	public async Task TruncatedTag_IsALostConnection()
	{
		byte[] wire = await PacketWire.WriteAsync(Protect, 0, [SshMessageNumbers.IGNORE]);

		await PacketWire.RefusedAsync(PacketWire.Reader(wire[..^4], Unprotect), SshDisconnectReason.ConnectionLost);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-021")]
	public async Task ShortTag_FollowedByAPacket_IsAMacError()
	{
		byte[] first = await PacketWire.WriteAsync(Protect, 0, [SshMessageNumbers.IGNORE]);
		byte[] both = await PacketWire.WriteAsync(Protect, 0, [SshMessageNumbers.IGNORE], [SshMessageNumbers.IGNORE]);
		byte[] wire = [.. both.AsSpan(0, first.Length - 4), .. both.AsSpan(first.Length)];

		await PacketWire.RefusedAsync(PacketWire.Reader(wire, Unprotect), SshDisconnectReason.MacError);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-014")]
	public async Task KeyThatDiffersByOneBit_IsAMacError()
	{
		byte[] wire = await PacketWire.WriteAsync(Protect, 0, [SshMessageNumbers.IGNORE, 1, 2, 3]);
		byte[] other = [.. _key];
		other[0] ^= 1;
		SshPacketReader reader = PacketWire.Reader(wire, target => target.Protect(
			SshAesGcmCipher.AeadAes256,
			SshAesGcmCipher.AeadAes256.CreateDecryptor(other, _iv)));

		await PacketWire.RefusedAsync(reader, SshDisconnectReason.MacError);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-036")]
	public async Task Rekey_StartsTheNewKeyAtTheNewIv()
	{
		await using PeerSession session = new();
		ToySigner signer = new(TestRegistry.HOST_KEY);
		PeerKexInit init = Init();
		await using SshTransport transport = await session.ConnectServerAsync(Server(signer), init);
		byte[] secret = KexPeer.Str(ToyKeyExchange.SharedSecret.Span);
		byte[] sessionId = Hash(session, signer, init, session.SutKexInit, secret);
		using GcmPeer oldReceive = Direction(secret, sessionId, sessionId, 'D', 'B');
		using GcmPeer oldSend = Direction(secret, sessionId, sessionId, 'C', 'A');
		await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, default), session.Token);
		await oldReceive.ReadAsync(session);

		await oldSend.SendAsync(session, init.ToPayload());
		byte[] serverInit = await oldReceive.ReadAsync(session);
		await oldSend.SendAsync(session, PeerSession.ClientMessage());
		Assert.Equal(ToyKeyExchange.SERVER_MESSAGE, (await oldReceive.ReadAsync(session))[0]);
		Assert.Equal(SshMessageNumbers.NEWKEYS, (await oldReceive.ReadAsync(session))[0]);
		await oldSend.SendAsync(session, [SshMessageNumbers.NEWKEYS]);
		byte[] hash = Hash(session, signer, init, serverInit, secret);
		using GcmPeer newReceive = Direction(secret, hash, sessionId, 'D', 'B');

		await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, new byte[] { 1 }), session.Token);

		Assert.Equal([SshMessageNumbers.GLOBAL_REQUEST, 1], await newReceive.ReadAsync(session));
	}

	private static PeerKexInit Init() => new()
	{
		CipherClientToServer = [SshCipherNames.AEAD_AES_128_GCM],
		CipherServerToClient = [SshCipherNames.AEAD_AES_128_GCM],
		MacClientToServer = [SshCipherNames.AEAD_AES_128_GCM],
		MacServerToClient = [SshCipherNames.AEAD_AES_128_GCM],
	};

	private static SshServerTransportOptions Server(ToySigner signer)
	{
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.Ciphers.Insert(0, SshAesGcmCipher.AeadAes128);
		options.HostKeys = [signer];

		return options;
	}

	private static byte[] Hash(PeerSession session, ToySigner signer, PeerKexInit init, byte[] serverInit, byte[] secret)
	{
		byte[] fields =
		[
			.. KexPeer.Str(signer.PublicKey.Blob.Span),
			.. KexPeer.Str(ToyKeyExchange.ClientValue.Span),
			.. KexPeer.Str(ToyKeyExchange.ServerValue.Span),
		];

		return KexPeer.ExchangeHash(HashAlgorithmName.SHA256, session, init, sutIsServer: true, fields, secret, serverInit);
	}

	private static GcmPeer Direction(byte[] secret, byte[] hash, byte[] sessionId, char key, char iv) => new(
		KexPeer.Derive(HashAlgorithmName.SHA256, secret, hash, key, sessionId, 16),
		KexPeer.Derive(HashAlgorithmName.SHA256, secret, hash, iv, sessionId, 12));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The writer owns and disposes the encryptor.")]
	private static void Protect(SshPacketWriter writer) =>
		writer.Protect(SshAesGcmCipher.AeadAes256, SshAesGcmCipher.AeadAes256.CreateEncryptor(_key, _iv));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader owns and disposes the decryptor.")]
	private static void Unprotect(SshPacketReader reader) =>
		reader.Protect(SshAesGcmCipher.AeadAes256, SshAesGcmCipher.AeadAes256.CreateDecryptor(_key, _iv));

	/// <summary>Writes payloads of 1 to 48 bytes and opens each with the .NET class.</summary>
	private static async Task AssertLayoutAsync(SshAesGcmCipher cipher, int keyLength)
	{
		byte[][] payloads = [.. Enumerable.Range(1, 48).Select(static length => (byte[])[SshMessageNumbers.IGNORE, .. new byte[length - 1]])];
		byte[] wire = await PacketWire.WriteAsync(
			writer => writer.Protect(cipher, cipher.CreateEncryptor(_key.AsSpan(0, keyLength), _iv)),
			0,
			payloads);
		using GcmPeer peer = new(_key[..keyLength], _iv);
		int offset = 0;

		foreach (byte[] payload in payloads)
		{
			int length = (int)BinaryPrimitives.ReadUInt32BigEndian(wire.AsSpan(offset));
			Assert.Equal(0, length % 16);

			Assert.Equal(payload, peer.Open(wire.AsSpan(offset, 4 + length + 16)));
			offset += 4 + length + 16;
		}

		Assert.Equal(wire.Length, offset);
	}
}
