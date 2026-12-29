// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Formats.Asn1;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>
/// The stored form of a composite key: PKCS#8 with the composite identifier, holding the 32 byte ML-DSA seed and then
/// the ECDSA key as <c>ECPrivateKey</c> with its curve.
/// </summary>
/// <remarks>
/// <para>
/// This is the form the composite draft of LAMPS gives, so other software that knows that draft reads the key.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-composite-sigs-01 section 4.1.4; RFC 5915 section 3; RFC 5958 section 2.
/// </para>
/// </remarks>
internal static class SshCompositePrivateKeyInfo
{
	/// <summary>id-MLDSA87-ECDSA-P384-SHA512.</summary>
	public const string OBJECT_IDENTIFIER = "1.3.6.1.5.5.7.6.49";

	private const string SECP384R1 = "1.3.132.0.34";

	private static readonly Asn1Tag _curveTag = new(TagClass.ContextSpecific, 0, isConstructed: true);

	public static byte[] Write(ReadOnlySpan<byte> seed, ReadOnlySpan<byte> scalar)
	{
		AsnWriter ecdsa = new(AsnEncodingRules.DER);

		using (ecdsa.PushSequence())
		{
			ecdsa.WriteInteger(1);
			ecdsa.WriteOctetString(scalar);

			using (ecdsa.PushSequence(_curveTag))
			{
				ecdsa.WriteObjectIdentifier(SECP384R1);
			}
		}

		byte[] key = new byte[seed.Length + ecdsa.GetEncodedLength()];
		AsnWriter writer = new(AsnEncodingRules.DER);

		try
		{
			seed.CopyTo(key);
			_ = ecdsa.Encode(key.AsSpan(seed.Length));

			using (writer.PushSequence())
			{
				writer.WriteInteger(0);

				using (writer.PushSequence())
				{
					writer.WriteObjectIdentifier(OBJECT_IDENTIFIER);
				}

				writer.WriteOctetString(key);
			}

			return writer.Encode();
		}
		finally
		{
			// Both writers zero what they held.
			ecdsa.Reset();
			writer.Reset();
			CryptographicOperations.ZeroMemory(key);
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the returned key owns it.")]
	public static SshCompositePrivateKey Read(ReadOnlySpan<byte> privateKeyInfo)
	{
		byte[] key = [];
		ECDsa? ecdsa = null;

		try
		{
			ReadOnlySpan<byte> info = Content(privateKeyInfo, Asn1Tag.Sequence);

			// The version is 0: there is no public key beside the private one.
			if (!Next(ref info, Asn1Tag.Integer).SequenceEqual((byte[])[0]))
			{
				throw Unused("The composite private key has another version.");
			}

			ReadOnlySpan<byte> algorithm = Next(ref info, Asn1Tag.Sequence);
			_ = Next(ref algorithm, Asn1Tag.ObjectIdentifier);
			key = Next(ref info, Asn1Tag.PrimitiveOctetString).ToArray();
			int seedLength = MLDsaAlgorithm.MLDsa87.PrivateSeedSizeInBytes;

			if (!algorithm.IsEmpty || !info.IsEmpty || key.Length <= seedLength || !NamesTheCurve(key.AsSpan(seedLength)))
			{
				throw Unused("The composite private key holds no key of nistP384.");
			}

			ecdsa = ECDsa.Create();
			ecdsa.ImportECPrivateKey(key.AsSpan(seedLength), out int read);

			if (read != key.Length - seedLength || ecdsa.KeySize != SshComposite.FIELD_LENGTH * 8)
			{
				throw Unused("The composite private key holds no key of nistP384.");
			}

			SshComposite.DemandPair(ecdsa, ecdsa.ExportParameters(includePrivateParameters: false));
			SshCompositePrivateKey composite = SshCompositePrivateKey.Import(key.AsSpan(0, seedLength), ecdsa);
			ecdsa = null;

			return composite;
		}
		catch (Exception exception) when (exception is AsnContentException or CryptographicException or PlatformNotSupportedException)
		{
			throw SshPostQuantumEncoding.Damaged("The composite private key is damaged.", exception);
		}
		finally
		{
			ecdsa?.Dispose();
			CryptographicOperations.ZeroMemory(key);
		}
	}

	private static SshKeyException Unused(string message) => SshPostQuantumEncoding.Damaged(message);

	// The curve is named inside the key (RFC 5915 section 3), and only nistP384 is taken.
	private static bool NamesTheCurve(ReadOnlySpan<byte> ecPrivateKey)
	{
		ReadOnlySpan<byte> key = Content(ecPrivateKey, Asn1Tag.Sequence);
		_ = Next(ref key, Asn1Tag.Integer);
		_ = Next(ref key, Asn1Tag.PrimitiveOctetString);

		if (key.IsEmpty)
		{
			return false;
		}

		ReadOnlySpan<byte> parameters = Next(ref key, _curveTag);

		return AsnDecoder.ReadObjectIdentifier(parameters, AsnEncodingRules.DER, out int consumed) == SECP384R1 && consumed == parameters.Length;
	}

	// The content of the one value of this tag that the bytes hold.
	private static ReadOnlySpan<byte> Content(ReadOnlySpan<byte> encoded, Asn1Tag tag)
	{
		ReadOnlySpan<byte> rest = encoded;
		ReadOnlySpan<byte> content = Next(ref rest, tag);

		return rest.IsEmpty ? content : throw Unused("The composite private key has bytes after it.");
	}

	// The content of the next value, which has to carry this tag; an identifier keeps its tag and length.
	private static ReadOnlySpan<byte> Next(scoped ref ReadOnlySpan<byte> rest, Asn1Tag expected)
	{
		Asn1Tag tag = AsnDecoder.ReadEncodedValue(rest, AsnEncodingRules.DER, out int offset, out int length, out int consumed);

		if (tag != expected)
		{
			throw Unused("The composite private key has another structure.");
		}

		ReadOnlySpan<byte> value = expected == Asn1Tag.ObjectIdentifier ? rest[..consumed] : rest.Slice(offset, length);
		rest = rest[consumed..];

		return value;
	}
}
