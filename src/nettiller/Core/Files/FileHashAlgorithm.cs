// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// The hash algorithm a device platform can compute for a file (the platform that prints MD5 does so with <c>verify /md5</c>).
/// </summary>
/// <remarks>
/// A command set names the algorithm of the digest it reads from the device (<see cref="FileTransferCommandSet.HashAlgorithm"/>); the transfer computes the digest of the content with the same algorithm and compares the two.
/// </remarks>
public enum FileHashAlgorithm
{
	/// <summary>MD5 (Cisco IOS <c>verify /md5</c>); an integrity check against accidental corruption, not a security control.</summary>
	Md5 = 0,

	/// <summary>SHA-256 (Linux <c>sha256sum</c>).</summary>
	Sha256 = 1,
}
