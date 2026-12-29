// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Signers.CertificateStore;

/// <summary>
/// The public key and signature blobs of RSA and ECDSA keys. The package needs no more of the wire format than this,
/// so it takes the contracts only.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 5; RFC 4253 section 6.6; RFC 5656 section 3.1; RFC 8332 section 3.
/// </para>
/// </remarks>
internal static class SshCertificateStoreBlobs
{
	public static SshPublicKey Rsa(RSAParameters key) =>
		new() { KeyType = "ssh-rsa", Blob = Strings(Ascii("ssh-rsa"), Mpint(key.Exponent), Mpint(key.Modulus)) };

	public static SshPublicKey Ecdsa(string identifier, ECPoint point)
	{
		string keyType = "ecdsa-sha2-" + identifier;

		// An uncompressed point: the byte 4, then both coordinates.
		return new SshPublicKey { KeyType = keyType, Blob = Strings(Ascii(keyType), Ascii(identifier), [4, .. point.X!, .. point.Y!]) };
	}

	public static byte[] RsaSignature(string algorithm, byte[] value) => Strings(Ascii(algorithm), value);

	// .NET gives r and s at a fixed width; the blob holds each as an mpint.
	public static byte[] EcdsaSignature(string algorithm, byte[] value) =>
		Strings(Ascii(algorithm), Strings(Mpint(value.AsSpan(0, value.Length / 2)), Mpint(value.AsSpan(value.Length / 2))));

	private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

	// An unsigned number: no leading zeros, and one zero in front where the top bit would read as a sign.
	private static byte[] Mpint(ReadOnlySpan<byte> value)
	{
		ReadOnlySpan<byte> digits = value.TrimStart((byte)0);

		return digits.Length > 0 && (digits[0] & 0x80) != 0 ? [0, .. digits] : digits.ToArray();
	}

	private static byte[] Strings(params ReadOnlySpan<byte[]> values)
	{
		int length = 0;

		foreach (byte[] value in values)
		{
			length += sizeof(uint) + value.Length;
		}

		byte[] strings = new byte[length];
		int position = 0;

		foreach (byte[] value in values)
		{
			BinaryPrimitives.WriteUInt32BigEndian(strings.AsSpan(position), (uint)value.Length);
			value.CopyTo(strings, position + sizeof(uint));
			position += sizeof(uint) + value.Length;
		}

		return strings;
	}
}
