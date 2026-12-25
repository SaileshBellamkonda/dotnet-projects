// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

namespace GoldBull.Ssh.Extensions.Experimental.Doubles;

/// <summary>
/// A client written out by hand, so that its KEXINIT can hold any names: ECDH on a NIST curve and AES-256-GCM
/// (RFC 5656 section 4; RFC 5647).
/// </summary>
internal sealed class RawClient(InMemoryCarrier carrier) : IAsyncDisposable
{
	public const string P256 = "ecdh-sha2-nistp256";
	public const string P384 = "ecdh-sha2-nistp384";
	public const byte INIT = 30;
	public const byte REPLY = 31;
	public const byte NEWKEYS = 21;

	private readonly ScriptedPeer _peer = new(carrier);
	private byte[] _myLine = [];
	private byte[] _theirLine = [];
	private Keys? _send;
	private Keys? _receive;

	/// <summary>Gets the session identifier, once the first exchange is done.</summary>
	public byte[] SessionId { get; private set; } = [];

	/// <summary>Sends the identification line and reads the server's, answering a challenge when given a secret.</summary>
	public async Task IdentifyAsync(byte[]? secret, CancellationToken cancellationToken)
	{
		byte[] line = await _peer.ReadLineAsync(cancellationToken).ConfigureAwait(false);
		string theirs = Encoding.UTF8.GetString(line).TrimEnd('\r', '\n');
		string mine = secret is null
			? ScriptedPeer.IDENTIFICATION
			: $"{ScriptedPeer.IDENTIFICATION} R={PreAuth.Response(PreAuth.Challenge(theirs), secret)}";
		await _peer.SendLineAsync(mine, cancellationToken).ConfigureAwait(false);
		_theirLine = Encoding.UTF8.GetBytes(theirs);
		_myLine = Encoding.UTF8.GetBytes(mine);
	}

	public static byte[] KexInit(IReadOnlyList<string> keyExchange, bool guess = false) => new PeerDataWriter()
		.WriteByte(SshMessageNumbers.KEXINIT)
		.WriteRaw(new byte[16])
		.WriteNameList([.. keyExchange])
		.WriteNameList("ecdsa-sha2-nistp256")
		.WriteNameList("aes256-gcm@openssh.com")
		.WriteNameList("aes256-gcm@openssh.com")
		.WriteNameList("hmac-sha2-256")
		.WriteNameList("hmac-sha2-256")
		.WriteNameList("none")
		.WriteNameList("none")
		.WriteNameList()
		.WriteNameList()
		.WriteBoolean(guess)
		.WriteUInt32(0)
		.ToArray();

	/// <summary>Makes the init message of a curve from a new key.</summary>
	public static (ECDiffieHellman Key, byte[] Point, byte[] Message) Init(string method)
	{
		ECDiffieHellman key = ECDiffieHellman.Create(method == P384 ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP256);
		ECParameters parameters = key.ExportParameters(includePrivateParameters: false);
		byte[] point = [4, .. parameters.Q.X!, .. parameters.Q.Y!];

		return (key, point, new PeerDataWriter().WriteByte(INIT).WriteString(point).ToArray());
	}

	public ValueTask SendAsync(byte[] payload, CancellationToken cancellationToken)
	{
		if (_send is null)
		{
			return _peer.SendPacketAsync(payload, cancellationToken);
		}

		int padding = 16 - ((1 + payload.Length) % 16);
		padding = padding < 4 ? padding + 16 : padding;
		byte[] plain = new byte[1 + payload.Length + padding];
		plain[0] = (byte)padding;
		payload.CopyTo(plain, 1);
		byte[] packet = new byte[4 + plain.Length + 16];
		BinaryPrimitives.WriteInt32BigEndian(packet, plain.Length);
		using AesGcm aes = new(_send.Key, 16);
		aes.Encrypt(_send.Next(), plain, packet.AsSpan(4, plain.Length), packet.AsSpan(4 + plain.Length), packet.AsSpan(0, 4));

		return _peer.SendBytesAsync(packet, cancellationToken);
	}

	public async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken)
	{
		if (_receive is null)
		{
			return await _peer.ReadPacketAsync(cancellationToken).ConfigureAwait(false);
		}

		byte[] lengthField = await _peer.ReadBytesAsync(4, cancellationToken).ConfigureAwait(false);
		int length = BinaryPrimitives.ReadInt32BigEndian(lengthField);
		Assert.InRange(length, 16, 35000);
		byte[] body = await _peer.ReadBytesAsync(length + 16, cancellationToken).ConfigureAwait(false);
		byte[] plain = new byte[length];
		using AesGcm aes = new(_receive.Key, 16);
		aes.Decrypt(_receive.Next(), body.AsSpan(0, length), body.AsSpan(length), plain, lengthField);

		return plain[1..^plain[0]];
	}

	/// <summary>Reads until a message with the number arrives.</summary>
	public async Task<byte[]> ExpectAsync(byte number, CancellationToken cancellationToken)
	{
		byte[] payload;

		do
		{
			payload = await ReceiveAsync(cancellationToken).ConfigureAwait(false);
		}
		while (payload[0] != number);

		return payload;
	}

	/// <summary>
	/// Sends the init of the method the server has to choose, checks the reply and the host signature over the hash of
	/// the payloads exactly as sent, and takes the new keys into use.
	/// </summary>
	public async Task FinishExchangeAsync(
		string method,
		byte[] offer,
		byte[] theirOffer,
		ECDsa hostKey,
		CancellationToken cancellationToken)
	{
		(ECDiffieHellman key, byte[] point, byte[] message) = Init(method);
		using ECDiffieHellman own = key;
		await SendAsync(message, cancellationToken).ConfigureAwait(false);
		PeerDataReader reply = new(await ExpectAsync(REPLY, cancellationToken).ConfigureAwait(false));
		reply.ReadByte();
		byte[] blob = reply.ReadString().ToArray();
		byte[] serverPoint = reply.ReadString().ToArray();
		byte[] signature = reply.ReadString().ToArray();
		Assert.Equal(point.Length, serverPoint.Length);
		HashAlgorithmName hashName = method == P384 ? HashAlgorithmName.SHA384 : HashAlgorithmName.SHA256;
		int half = (serverPoint.Length - 1) / 2;
		using ECDiffieHellman theirs = ECDiffieHellman.Create(new ECParameters
		{
			Curve = method == P384 ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP256,
			Q = new ECPoint { X = serverPoint[1..(1 + half)], Y = serverPoint[(1 + half)..] },
		});
		byte[] secret = own.DeriveRawSecretAgreement(theirs.PublicKey);
		byte[] encodedSecret = new PeerDataWriter().WriteMpint(new System.Numerics.BigInteger(secret, isUnsigned: true, isBigEndian: true)).ToArray();
		byte[] input =
		[
			.. new PeerDataWriter()
				.WriteString(_myLine)
				.WriteString(_theirLine)
				.WriteString(offer)
				.WriteString(theirOffer)
				.WriteString(blob)
				.WriteString(point)
				.WriteString(serverPoint)
				.ToArray(),
			.. encodedSecret,
		];
		byte[] hash = CryptographicOperations.HashData(hashName, input);
		PeerDataReader outer = new(signature);
		Assert.Equal("ecdsa-sha2-nistp256", outer.ReadText());
		PeerDataReader numbers = new(outer.ReadString());
		byte[] fixedForm = [.. Fixed(numbers.ReadString().Span), .. Fixed(numbers.ReadString().Span)];
		Assert.True(hostKey.VerifyData(hash, fixedForm, HashAlgorithmName.SHA256), "The host signature does not cover the payloads as sent.");
		await ExpectAsync(NEWKEYS, cancellationToken).ConfigureAwait(false);
		await SendAsync([NEWKEYS], cancellationToken).ConfigureAwait(false);
		SessionId = SessionId.Length == 0 ? hash : SessionId;
		byte[] Derive(char purpose, int length) =>
			CryptographicOperations.HashData(hashName, (byte[])[.. encodedSecret, .. hash, (byte)purpose, .. SessionId])[..length];
		_send = new Keys(Derive('C', 32), Derive('A', 12));
		_receive = new Keys(Derive('D', 32), Derive('B', 12));
	}

	public ValueTask DisposeAsync() => _peer.DisposeAsync();

	private static byte[] Fixed(ReadOnlySpan<byte> number)
	{
		ReadOnlySpan<byte> digits = number.TrimStart((byte)0);
		byte[] fixedForm = new byte[32];
		digits.CopyTo(fixedForm.AsSpan(32 - digits.Length));

		return fixedForm;
	}

	/// <summary>The key and the invocation counter of one direction (RFC 5647 section 7.1).</summary>
	private sealed class Keys(byte[] key, byte[] iv)
	{
		public byte[] Key => key;

		public byte[] Next()
		{
			byte[] current = [.. iv];
			BinaryPrimitives.WriteUInt64BigEndian(iv.AsSpan(4), BinaryPrimitives.ReadUInt64BigEndian(iv.AsSpan(4)) + 1);

			return current;
		}
	}
}
