// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// Compresses the payloads of one direction.
/// </summary>
/// <remarks>
/// <para>
/// An instance belongs to one direction of one connection, is used by one thread at a time and keeps its history from
/// one payload to the next.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.2.
/// </para>
/// </remarks>
public interface ISshCompressor : IDisposable
{
	/// <summary>Compresses one payload.</summary>
	/// <param name="payload">The payload. It can hold secrets and is not used after the call returns.</param>
	/// <param name="output">
	/// Receives all the output of this payload, flushed so that the peer can restore it without waiting for more.
	/// </param>
	void Compress(ReadOnlySpan<byte> payload, IBufferWriter<byte> output);
}
