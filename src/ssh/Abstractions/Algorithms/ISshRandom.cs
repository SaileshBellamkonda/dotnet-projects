// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// The source of the random bytes a connection uses.
/// </summary>
/// <remarks>
/// <para>
/// An implementation is cryptographically strong and safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 6 and 7.1.
/// </para>
/// </remarks>
public interface ISshRandom
{
	/// <summary>Fills a buffer with random bytes.</summary>
	/// <param name="destination">The buffer to fill completely. It is not used after the call returns.</param>
	void Fill(Span<byte> destination);
}
