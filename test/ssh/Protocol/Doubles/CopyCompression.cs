// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A compression method that copies, and records each context it makes.</summary>
internal sealed class CopyCompression(string name) : ISshCompressionAlgorithm
{
	public CryptoLog? Log { get; init; }

	public string Name => name;

	public bool StartsAfterAuthentication => false;

	public ISshCompressor CreateCompressor()
	{
		Log?.Compressions.Enqueue((name, true));

		return new Copier();
	}

	public ISshDecompressor CreateDecompressor()
	{
		Log?.Compressions.Enqueue((name, false));

		return new Copier();
	}

	private sealed class Copier : ISshCompressor, ISshDecompressor
	{
		public void Compress(ReadOnlySpan<byte> payload, IBufferWriter<byte> output) => output.Write(payload);

		public void Decompress(ReadOnlySpan<byte> data, IBufferWriter<byte> output, int maximumLength)
		{
			if (data.Length > maximumLength)
			{
				throw new SshException("The payload is too long.") { DisconnectReason = SshDisconnectReason.CompressionError };
			}

			output.Write(data);
		}

		public void Dispose()
		{
		}
	}
}
