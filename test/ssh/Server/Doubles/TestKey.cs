// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>
/// A user or host key whose blob and signatures are written here from RFC 4253, RFC 5656 and RFC 8332 with .NET alone,
/// so that the server is not checked against its own encoder.
/// </summary>
internal sealed class TestKey : IDisposable
{
	private readonly ECDsa? _ecdsa;
	private readonly RSA? _rsa;

	private TestKey(ECDsa ecdsa)
	{
		_ecdsa = ecdsa;
		Algorithm = "ecdsa-sha2-nistp256";
		ECPoint point = ecdsa.ExportParameters(includePrivateParameters: false).Q;
		Blob = new PeerDataWriter().WriteString(Algorithm).WriteString("nistp256").WriteString([4, .. point.X!, .. point.Y!]).ToArray();
	}

	private TestKey(RSA rsa, string algorithm)
	{
		_rsa = rsa;
		Algorithm = algorithm;
		RSAParameters parameters = rsa.ExportParameters(includePrivateParameters: false);
		Blob = RsaBlob(parameters.Exponent!, parameters.Modulus!);
	}

	/// <summary>Gets the public key algorithm name a request states.</summary>
	public string Algorithm { get; }

	public byte[] Blob { get; }

	public SshPublicKey PublicKey => AsPublicKey(Blob);

	public string Fingerprint => FingerprintOf(Blob);

	public static TestKey Ecdsa() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	public static TestKey Rsa(int bits = 2048, string algorithm = "rsa-sha2-256") => new(RSA.Create(bits), algorithm);

	public static SshPublicKey AsPublicKey(byte[] blob)
	{
		PeerDataReader reader = new(blob);

		return new SshPublicKey { KeyType = reader.ReadText(), Blob = blob };
	}

	public static string FingerprintOf(byte[] blob) => "SHA256:" + Convert.ToBase64String(SHA256.HashData(blob)).TrimEnd('=');

	/// <summary>Makes an RSA key blob whose modulus has exactly <paramref name="bits"/> bits. Nobody can sign with it.</summary>
	public static byte[] RsaBlobOfSize(int bits)
	{
		byte[] modulus = RandomNumberGenerator.GetBytes((bits + 7) / 8);
		int top = (bits - 1) % 8;
		modulus[0] = (byte)((modulus[0] & ((1 << top) - 1)) | (1 << top));
		modulus[^1] |= 1;

		return RsaBlob([1, 0, 1], modulus);
	}

	/// <summary>Returns the signature blob over <paramref name="data"/>.</summary>
	/// <param name="data">The bytes to sign.</param>
	/// <param name="name">The algorithm name the blob states, the key's own by default.</param>
	public byte[] Sign(byte[] data, string? name = null)
	{
		if (_rsa is not null)
		{
			HashAlgorithmName hash = Algorithm == "rsa-sha2-512" ? HashAlgorithmName.SHA512 : HashAlgorithmName.SHA256;

			return new PeerDataWriter().WriteString(name ?? Algorithm).WriteString(_rsa.SignData(data, hash, RSASignaturePadding.Pkcs1)).ToArray();
		}

		byte[] pair = _ecdsa!.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
		byte[] inner = new PeerDataWriter().WriteMpint(Unsigned(pair.AsSpan(0, 32))).WriteMpint(Unsigned(pair.AsSpan(32))).ToArray();

		return new PeerDataWriter().WriteString(name ?? Algorithm).WriteString(inner).ToArray();
	}

	public void Dispose()
	{
		_ecdsa?.Dispose();
		_rsa?.Dispose();
	}

	private static byte[] RsaBlob(byte[] exponent, byte[] modulus) =>
		new PeerDataWriter().WriteString("ssh-rsa").WriteMpint(Unsigned(exponent)).WriteMpint(Unsigned(modulus)).ToArray();

	private static BigInteger Unsigned(ReadOnlySpan<byte> value) => new(value, isUnsigned: true, isBigEndian: true);
}
