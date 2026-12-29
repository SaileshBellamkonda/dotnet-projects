// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A stream that hands out its bytes in the slices a test chooses.</summary>
/// <param name="data">The bytes.</param>
/// <param name="slice">The most bytes of the next read.</param>
internal sealed class SlicedStream(byte[] data, Func<int> slice) : MemoryStream(data, writable: false)
{
	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return new(Read(buffer.Span[..Math.Min(buffer.Length, slice())]));
	}
}
