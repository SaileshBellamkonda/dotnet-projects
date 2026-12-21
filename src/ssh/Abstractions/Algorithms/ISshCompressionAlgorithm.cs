// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// A compression method. <c>none</c> is one too.
/// </summary>
/// <remarks>
/// <para>
/// Compression applies to the payload of a packet only, before encryption.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.2.
/// </para>
/// </remarks>
public interface ISshCompressionAlgorithm : ISshAlgorithm
{
	/// <summary>Gets a value that indicates whether the method starts only after user authentication.</summary>
	/// <value>
	/// <see langword="true"/> when payloads stay uncompressed until authentication succeeds, as the method's own
	/// definition says.
	/// </value>
	bool StartsAfterAuthentication { get; }

	/// <summary>Creates the object that compresses the payloads one side sends.</summary>
	/// <returns>A new compressor with an empty history, which the caller owns and disposes.</returns>
	ISshCompressor CreateCompressor();

	/// <summary>Creates the object that decompresses the payloads one side receives.</summary>
	/// <returns>A new decompressor with an empty history, which the caller owns and disposes.</returns>
	ISshDecompressor CreateDecompressor();
}
