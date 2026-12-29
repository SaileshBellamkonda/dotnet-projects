// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// An RSA host key made with <see cref="RSA"/> of the .NET class library, with the blob of RFC 4253 section 6.6 and the
/// signatures of RFC 8332 section 3.
/// </summary>
internal sealed class RsaHostKey(int bits = 2048) : IDisposable
{
	private readonly RSA _key = RSA.Create(bits);

	public RSA Key => _key;

	public byte[] Blob
	{
		get
		{
			RSAParameters parameters = _key.ExportParameters(includePrivateParameters: false);

			return Encode(Unsigned(parameters.Exponent), Unsigned(parameters.Modulus));
		}
	}

	/// <summary>Gets a public key blob with the given numbers.</summary>
	public static byte[] Encode(BigInteger exponent, BigInteger modulus) =>
		new PeerDataWriter().WriteString("ssh-rsa").WriteMpint(exponent).WriteMpint(modulus).ToArray();

	/// <summary>Signs data and names the signature as given.</summary>
	public byte[] Sign(ReadOnlySpan<byte> data, HashAlgorithmName hash, string name) =>
		new PeerDataWriter().WriteString(name).WriteString(_key.SignData(data.ToArray(), hash, RSASignaturePadding.Pkcs1)).ToArray();

	public void Dispose() => _key.Dispose();

	private static BigInteger Unsigned(byte[]? value) => new(value, isUnsigned: true, isBigEndian: true);
}
