// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The <c>none</c> compression, which leaves payloads as they are.</summary>
/// <remarks>Specification: RFC 4253 section 6.2.</remarks>
public sealed class SshNoCompression : ISshCompressionAlgorithm
{
	/// <inheritdoc />
	public string Name => SshCompressionNames.NONE;

	/// <inheritdoc />
	public bool StartsAfterAuthentication => false;

	/// <inheritdoc />
	public ISshCompressor CreateCompressor() => new Copy();

	/// <inheritdoc />
	public ISshDecompressor CreateDecompressor() => new Copy();

	private sealed class Copy : ISshCompressor, ISshDecompressor
	{
		public void Compress(ReadOnlySpan<byte> payload, IBufferWriter<byte> output)
		{
			ArgumentNullException.ThrowIfNull(output);
			output.Write(payload);
		}

		public void Decompress(ReadOnlySpan<byte> data, IBufferWriter<byte> output, int maximumLength)
		{
			ArgumentNullException.ThrowIfNull(output);

			if (data.Length > maximumLength)
			{
				throw new SshException("The payload is longer than allowed.") { DisconnectReason = SshDisconnectReason.CompressionError };
			}

			output.Write(data);
		}

		public void Dispose()
		{
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshNoCompression;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshNoCompression).GetHashCode(StringComparison.Ordinal);
}
