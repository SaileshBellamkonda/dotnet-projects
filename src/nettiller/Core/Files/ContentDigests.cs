// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// The digests of one file's content, computed in a single pass.
/// </summary>
/// <param name="Sha256">The upper-case hexadecimal SHA-256 (always computed; reported in the transfer result).</param>
/// <param name="Md5">The upper-case hexadecimal MD5, or <see langword="null"/> when no platform check needed it.</param>
/// <param name="Length">The number of bytes hashed.</param>
internal sealed record ContentDigests(string Sha256, string? Md5, long Length)
{
	/// <summary>Gets the digest that a platform compares with the one printed by the device.</summary>
	/// <param name="algorithm">The platform hash algorithm.</param>
	/// <returns>The digest.</returns>
	/// <exception cref="InvalidOperationException">Thrown when MD5 is requested but was not computed.</exception>
	internal string For(FileHashAlgorithm algorithm) => algorithm switch
	{
		FileHashAlgorithm.Sha256 => Sha256,
		_ => Md5 ?? throw new InvalidOperationException("The MD5 digest was not computed."),
	};
}
