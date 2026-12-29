// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>The PKCS#8 structure around a private key.</summary>
/// <remarks>Specification: RFC 5958 section 2.</remarks>
internal static class SshPrivateKeyInfo
{
	/// <summary>Reads the object identifier of the algorithm, so that a key type takes its own keys only.</summary>
	/// <returns>The identifier, or <see langword="null"/> when the bytes are not this structure.</returns>
	public static string? Algorithm(ReadOnlySpan<byte> privateKeyInfo)
	{
		try
		{
			AsnDecoder.ReadSequence(privateKeyInfo, AsnEncodingRules.BER, out int offset, out int length, out _);
			ReadOnlySpan<byte> rest = privateKeyInfo.Slice(offset, length);
			_ = AsnDecoder.ReadIntegerBytes(rest, AsnEncodingRules.BER, out int version);
			rest = rest[version..];
			AsnDecoder.ReadSequence(rest, AsnEncodingRules.BER, out offset, out length, out _);

			return AsnDecoder.ReadObjectIdentifier(rest.Slice(offset, length), AsnEncodingRules.BER, out _);
		}
		catch (AsnContentException)
		{
			return null;
		}
	}
}
