// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// Decompresses the payloads of one direction.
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
public interface ISshDecompressor : IDisposable
{
	/// <summary>Decompresses one payload.</summary>
	/// <param name="data">The compressed payload, which is untrusted and not used after the call returns.</param>
	/// <param name="output">Receives the payload.</param>
	/// <param name="maximumLength">
	/// The longest payload allowed. Decompression stops as soon as the output would pass it, before more is produced.
	/// </param>
	/// <exception cref="SshException">
	/// Thrown with <see cref="SshDisconnectReason.CompressionError"/> when the data is corrupt or the output would be
	/// too long.
	/// </exception>
	void Decompress(ReadOnlySpan<byte> data, IBufferWriter<byte> output, int maximumLength);
}
