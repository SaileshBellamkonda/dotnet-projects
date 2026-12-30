// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Org.BouncyCastle.Crypto.Parameters;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// The public key and signature blobs of <c>ssh-ed25519</c>: RFC 8709 sections 4 and 6.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8709 sections 4 and 6.
/// </para>
/// </remarks>
internal static class SshEd25519Encoding
{
	/// <summary>The name of the key type and of the signature algorithm.</summary>
	public const string NAME = SshBouncyCastleAlgorithmNames.SSH_ED25519;

	/// <summary>The length of a public key and of a private key seed.</summary>
	public const int KEY_SIZE = 32;

	/// <summary>The length of a signature.</summary>
	public const int SIGNATURE_SIZE = 64;

	/// <summary>Encodes a blob: the name, then the value.</summary>
	/// <param name="value">The public key or the signature.</param>
	/// <returns>The blob.</returns>
	public static byte[] Encode(byte[] value) => SshExchangeData.Strings(SshExchangeData.Name(NAME), value);

	/// <summary>Reads the value of a blob.</summary>
	/// <param name="blob">The blob, which is untrusted.</param>
	/// <param name="size">The length the value has to have.</param>
	/// <param name="value">The value.</param>
	/// <returns><see langword="false"/> when the blob is not exactly the name and a value of that length.</returns>
	public static bool TryDecode(ReadOnlySpan<byte> blob, int size, out byte[] value)
	{
		value = [];
		if (!SshExchangeData.TryRead(ref blob, out ReadOnlySpan<byte> name)
			|| !name.SequenceEqual(SshExchangeData.Name(NAME))
			|| !SshExchangeData.TryRead(ref blob, out ReadOnlySpan<byte> field)
			|| field.Length != size
			|| !blob.IsEmpty)
		{
			return false;
		}

		value = field.ToArray();
		return true;
	}

	/// <summary>Reads the public key of a blob and lets BouncyCastle check that it is a point of the curve.</summary>
	/// <param name="blob">The blob, which is untrusted.</param>
	/// <returns>The key, or <see langword="null"/> when the blob holds none.</returns>
	public static Ed25519PublicKeyParameters? DecodePublicKey(ReadOnlySpan<byte> blob)
	{
		if (!TryDecode(blob, KEY_SIZE, out byte[] key))
		{
			return null;
		}

		try
		{
			return new Ed25519PublicKeyParameters(key);
		}
		catch (ArgumentException)
		{
			return null;
		}
	}
}
