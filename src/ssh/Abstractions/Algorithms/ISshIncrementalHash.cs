// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// One digest computation that takes its data in pieces.
/// </summary>
/// <remarks>
/// <para>
/// It can hold secrets between calls. Disposing it clears what it holds, as far as the hash underneath allows. One
/// instance serves one thread at a time.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7.2 and 8.
/// </para>
/// </remarks>
public interface ISshIncrementalHash : IDisposable
{
	/// <summary>Takes the next piece of the data.</summary>
	/// <param name="data">The piece. It is not used after the call returns.</param>
	void Append(ReadOnlySpan<byte> data);

	/// <summary>Writes the digest of everything appended and starts afresh.</summary>
	/// <param name="destination">Receives the digest; it is exactly <see cref="ISshHash.HashLength"/> bytes long.</param>
	void GetHashAndReset(Span<byte> destination);
}
