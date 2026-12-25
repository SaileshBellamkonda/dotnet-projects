// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.TestKit.Peers;

namespace GoldBull.Ssh.Algorithms.Experimental.Doubles;

/// <summary>The key exchange with ML-KEM alone, done by the test (mlkem section 3; RFC 4253 sections 7 and 8).</summary>
internal static class KexPeer
{
	public const byte NEWKEYS = 21;
	public const byte INIT = 30;
	public const byte REPLY = 31;
	public const string CIPHER = "aes256-gcm@openssh.com";
	public const string HOST_KEY = "ecdsa-sha2-nistp256";

	public static byte[] KexInit(
		IReadOnlyList<string> keyExchange,
		string hostKey = HOST_KEY,
		string cipher = CIPHER,
		string mac = "hmac-sha2-256",
		string compression = "none") => new PeerDataWriter()
		.WriteByte(SshMessageNumbers.KEXINIT)
		.WriteRaw(new byte[16])
		.WriteNameList([.. keyExchange])
		.WriteNameList(hostKey)
		.WriteNameList(cipher)
		.WriteNameList(cipher)
		.WriteNameList(mac)
		.WriteNameList(mac)
		.WriteNameList(compression)
		.WriteNameList(compression)
		.WriteNameList()
		.WriteNameList()
		.WriteBoolean(false)
		.WriteUInt32(0)
		.ToArray();

	public static MLKemAlgorithm ParameterSet(string method) => method switch
	{
		"mlkem512-sha256" => MLKemAlgorithm.MLKem512,
		"mlkem768-sha256" => MLKemAlgorithm.MLKem768,
		_ => MLKemAlgorithm.MLKem1024,
	};

	public static HashAlgorithmName HashOf(string method) =>
		method.EndsWith("sha384", StringComparison.Ordinal) ? HashAlgorithmName.SHA384 : HashAlgorithmName.SHA256;

	/// <summary>Computes H, with the shared secret as a string (mlkem section 3).</summary>
	public static byte[] ExchangeHash(string method, params ReadOnlySpan<byte[]> fields)
	{
		PeerDataWriter writer = new();

		foreach (byte[] field in fields)
		{
			writer.WriteString(field);
		}

		return CryptographicOperations.HashData(HashOf(method), writer.ToArray());
	}

	/// <summary>Derives a key of RFC 4253 section 7.2 in the first exchange, with K encoded as a string.</summary>
	public static byte[] Derive(string method, byte[] secret, byte[] exchangeHash, char purpose, int length)
	{
		byte[] input = [.. Wire.String(secret), .. exchangeHash, (byte)purpose, .. exchangeHash];

		return CryptographicOperations.HashData(HashOf(method), input)[..length];
	}

	/// <summary>Reads the first packet after NEWKEYS, encrypted with AES-256-GCM (RFC 5647).</summary>
	public static async Task<byte[]> ReadFirstEncryptedAsync(
		ScriptedPeer peer,
		byte[] key,
		byte[] iv,
		CancellationToken cancellationToken)
	{
		byte[] lengthField = await peer.ReadBytesAsync(sizeof(uint), cancellationToken).ConfigureAwait(false);
		int length = (int)BinaryPrimitives.ReadUInt32BigEndian(lengthField);
		Assert.InRange(length, 16, 35000);
		byte[] body = await peer.ReadBytesAsync(length + 16, cancellationToken).ConfigureAwait(false);
		byte[] plain = new byte[length];
		using AesGcm aes = new(key, 16);
		aes.Decrypt(iv, body.AsSpan(0, length), body.AsSpan(length), plain, lengthField);

		return plain[1..^plain[0]];
	}

	/// <summary>Reads an identification line without its line end.</summary>
	public static async Task<byte[]> ReadIdentificationAsync(ScriptedPeer peer, CancellationToken cancellationToken)
	{
		byte[] line = await peer.ReadLineAsync(cancellationToken).ConfigureAwait(false);

		return Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(line).TrimEnd('\r', '\n'));
	}
}

/// <summary>An ECDSA host key of a scripted server, with the blob and signatures of RFC 5656.</summary>
internal sealed class ScriptedHostKey : IDisposable
{
	private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

	public byte[] Blob
	{
		get
		{
			ECParameters point = _key.ExportParameters(includePrivateParameters: false);

			return new PeerDataWriter()
				.WriteString(KexPeer.HOST_KEY)
				.WriteString("nistp256")
				.WriteString((byte[])[4, .. point.Q.X!, .. point.Q.Y!])
				.ToArray();
		}
	}

	public byte[] Sign(byte[] data)
	{
		byte[] fixedForm = _key.SignData(data, HashAlgorithmName.SHA256);
		byte[] numbers = new PeerDataWriter()
			.WriteMpint(new System.Numerics.BigInteger(fixedForm.AsSpan(0, 32), isUnsigned: true, isBigEndian: true))
			.WriteMpint(new System.Numerics.BigInteger(fixedForm.AsSpan(32), isUnsigned: true, isBigEndian: true))
			.ToArray();

		return Wire.Blob(KexPeer.HOST_KEY, numbers);
	}

	/// <summary>Verifies a signature of another host key blob of the same kind.</summary>
	public static bool Verify(byte[] blob, byte[] data, byte[] signature)
	{
		PeerDataReader fields = new(blob);
		fields.ReadString();
		fields.ReadString();
		byte[] point = fields.ReadString().ToArray();
		using ECDsa key = ECDsa.Create(new ECParameters
		{
			Curve = ECCurve.NamedCurves.nistP256,
			Q = new ECPoint { X = point[1..33], Y = point[33..] },
		});
		PeerDataReader numbers = new(Wire.Value(signature, KexPeer.HOST_KEY));
		byte[] fixedForm = [.. Wire.Fixed(numbers.ReadString().Span, 32), .. Wire.Fixed(numbers.ReadString().Span, 32)];

		return key.VerifyData(data, fixedForm, HashAlgorithmName.SHA256);
	}

	public void Dispose() => _key.Dispose();
}
