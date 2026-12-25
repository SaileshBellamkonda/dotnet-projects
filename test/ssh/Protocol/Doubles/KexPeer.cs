// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// The peer's side of a key exchange, computed with the .NET class library from the byte layouts of RFC 4253 sections
/// 7.2 and 8 and RFC 5656 section 4.
/// </summary>
internal static class KexPeer
{
	/// <summary>Gets options for the side under test with one method before the toy method.</summary>
	public static SshServerTransportOptions Server(ISshKeyExchangeAlgorithm method, CryptoLog log, ISshSigner? hostKey = null)
	{
		TestRegistry registry = TestRegistry.Default(log);
		registry.KeyExchanges.Insert(0, method);
		SshServerTransportOptions options = PeerSession.ServerOptions(registry);

		if (hostKey is not null)
		{
			options.HostKeys = [hostKey];
		}

		return options;
	}

	/// <inheritdoc cref="Server"/>
	public static SshClientTransportOptions Client(ISshKeyExchangeAlgorithm method, CryptoLog log, ISshPublicKeyAlgorithm? hostKey = null)
	{
		TestRegistry registry = TestRegistry.Default(log);
		registry.KeyExchanges.Insert(0, method);

		if (hostKey is not null)
		{
			registry.PublicKeyAlgorithms.Add(hostKey);
		}

		return PeerSession.ClientOptions(registry);
	}

	/// <summary>Gets the KEXINIT of the peer that offers one method.</summary>
	public static PeerKexInit Init(string method, string hostKey = TestRegistry.HOST_KEY) =>
		new() { KeyExchange = [method], HostKey = [hostKey] };

	public static byte[] Str(ReadOnlySpan<byte> value) => new PeerDataWriter().WriteString(value).ToArray();

	public static byte[] Mpint(ReadOnlySpan<byte> unsigned) =>
		new PeerDataWriter().WriteMpint(new BigInteger(unsigned, isUnsigned: true, isBigEndian: true)).ToArray();

	public static byte[] Hash(HashAlgorithmName hash, ReadOnlySpan<byte> data) => CryptographicOperations.HashData(hash, data);

	/// <summary>
	/// Computes H from the identifications, the KEXINIT payloads, the fields of the method and the encoded secret.
	/// </summary>
	public static byte[] ExchangeHash(
		HashAlgorithmName hash,
		PeerSession session,
		PeerKexInit init,
		bool sutIsServer,
		byte[] fields,
		byte[] encodedSecret,
		byte[]? sutKexInit = null)
	{
		string clientLine = sutIsServer ? ScriptedPeer.IDENTIFICATION : session.SutIdentification;
		string serverLine = sutIsServer ? session.SutIdentification : ScriptedPeer.IDENTIFICATION;
		sutKexInit ??= session.SutKexInit;
		byte[] clientInit = sutIsServer ? init.ToPayload() : sutKexInit;
		byte[] serverInit = sutIsServer ? sutKexInit : init.ToPayload();
		byte[] data = new PeerDataWriter()
			.WriteString(clientLine)
			.WriteString(serverLine)
			.WriteString(clientInit)
			.WriteString(serverInit)
			.WriteRaw(fields)
			.WriteRaw(encodedSecret)
			.ToArray();

		return Hash(hash, data);
	}

	/// <summary>Derives one key as <c>HASH(K || H || X || session_id)</c>, extended while it is too short.</summary>
	public static byte[] Derive(HashAlgorithmName hash, byte[] encodedSecret, byte[] exchangeHash, char purpose, byte[] sessionId, int length)
	{
		List<byte> key = [.. Hash(hash, [.. encodedSecret, .. exchangeHash, (byte)purpose, .. sessionId])];

		while (key.Count < length)
		{
			key.AddRange(Hash(hash, [.. encodedSecret, .. exchangeHash, .. key]));
		}

		return [.. key.Take(length)];
	}

	/// <summary>
	/// Checks that the cipher of the side under test got the keys and IVs of this exchange: 16 and 8 bytes for
	/// <see cref="PlainCipher"/>.
	/// </summary>
	public static void AssertKeys(CryptoLog log, bool sutIsServer, HashAlgorithmName hash, byte[] encodedSecret, byte[] exchangeHash, byte[]? sessionId = null)
	{
		sessionId ??= exchangeHash;

		foreach (bool outbound in (bool[])[true, false])
		{
			bool toClient = outbound == sutIsServer;
			byte[] key = Derive(hash, encodedSecret, exchangeHash, toClient ? 'D' : 'C', sessionId, 16);
			byte[] iv = Derive(hash, encodedSecret, exchangeHash, toClient ? 'B' : 'A', sessionId, 8);

			Assert.Equal(Convert.ToHexString(key) + Convert.ToHexString(iv), log.Keys.Last(entry => entry.Outbound == outbound).KeyAndIv);
		}
	}

	/// <summary>Gets the uncompressed form of the public point.</summary>
	public static byte[] Point(ECDiffieHellman key)
	{
		ECPoint point = key.ExportParameters(includePrivateParameters: false).Q;

		return [4, .. point.X!, .. point.Y!];
	}

	/// <summary>Computes the x coordinate of the shared point with an uncompressed point of the other side.</summary>
	public static byte[] Agree(ECDiffieHellman own, ReadOnlySpan<byte> point)
	{
		int length = (point.Length - 1) / 2;
		ECParameters parameters = new()
		{
			Curve = own.ExportParameters(includePrivateParameters: false).Curve,
			Q = new ECPoint { X = point.Slice(1, length).ToArray(), Y = point[(1 + length)..].ToArray() },
		};
		using ECDiffieHellman other = ECDiffieHellman.Create(parameters);

		return own.DeriveRawSecretAgreement(other.PublicKey);
	}
}
