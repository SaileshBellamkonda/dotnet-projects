// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// Computes and checks the tags of one direction under one key.
/// </summary>
/// <remarks>
/// <para>
/// An instance belongs to one direction of one connection and is used by one thread at a time.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.4.
/// </para>
/// </remarks>
public interface ISshMac : IDisposable
{
	/// <summary>Computes the tag of a packet.</summary>
	/// <param name="sequenceNumber">The sequence number of the packet, which goes into the tag before the packet.</param>
	/// <param name="packet">The bytes the tag covers. The buffer is not used after the call returns.</param>
	/// <param name="tag">Receives the tag, <see cref="ISshMacAlgorithm.TagLength"/> bytes.</param>
	void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag);

	/// <summary>Checks the tag of a packet.</summary>
	/// <param name="sequenceNumber">The sequence number of the packet.</param>
	/// <param name="packet">The bytes the tag covers. The buffer is not used after the call returns.</param>
	/// <param name="tag">The received tag.</param>
	/// <returns>
	/// <see langword="true"/> when the tag is right. The comparison takes the same time wherever the tags differ.
	/// </returns>
	bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag);
}
