// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Lode.Testing;

/// <summary>
/// A buffer writer that hands out spans of 16 bytes, or of the size asked for when that is larger.
/// </summary>
internal sealed class SmallSpanBufferWriter : IBufferWriter<byte>
{
	private readonly ArrayBufferWriter<byte> _written = new();
	private byte[] _pending = [];

	/// <summary>Gets the bytes written so far.</summary>
	/// <value>The bytes, in the order written.</value>
	public ReadOnlySpan<byte> Written => _written.WrittenSpan;

	/// <inheritdoc/>
	public void Advance(int count)
	{
		ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _pending.Length);
		_written.Write(_pending.AsSpan(0, count));
		_pending = [];
	}

	/// <inheritdoc/>
	public Memory<byte> GetMemory(int sizeHint = 0)
	{
		_pending = new byte[Math.Max(sizeHint, 16)];
		return _pending;
	}

	/// <inheritdoc/>
	public Span<byte> GetSpan(int sizeHint = 0)
		=> GetMemory(sizeHint).Span;
}
