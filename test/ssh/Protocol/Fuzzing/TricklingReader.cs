// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.IO.Pipelines;

namespace GoldBull.Ssh.Protocol.Fuzzing;

/// <summary>
/// A pipe reader that shows its data a few bytes at a time and always completes at once, so that a parser is run on
/// partial input on one thread and its allocations can be measured there.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fuzz case has to come out the same from its seed.")]
internal sealed class TricklingReader(byte[] data, Random random) : PipeReader
{
	private int _consumed;
	private int _visible;
	private bool _examinedAll = true;

	public override void AdvanceTo(SequencePosition consumed) => AdvanceTo(consumed, consumed);

	public override void AdvanceTo(SequencePosition consumed, SequencePosition examined)
	{
		// The positions are those of the sequence over the whole array, so their integers are offsets into it.
		ArgumentOutOfRangeException.ThrowIfLessThan(consumed.GetInteger(), _consumed);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(examined.GetInteger(), _visible);
		_consumed = consumed.GetInteger();
		_examinedAll = examined.GetInteger() == _visible;
	}

	public override ValueTask<ReadResult> ReadAsync(CancellationToken cancellationToken = default)
	{
		if (_examinedAll && _visible < data.Length)
		{
			_visible += Math.Min(data.Length - _visible, random.Next(1, random.Next(2) == 0 ? 8 : 4096));
		}

		ReadOnlySequence<byte> buffer = new(data, _consumed, _visible - _consumed);

		return ValueTask.FromResult(new ReadResult(buffer, isCanceled: false, isCompleted: _visible == data.Length));
	}

	public override bool TryRead(out ReadResult result)
	{
		result = default;

		return false;
	}

	public override void CancelPendingRead()
	{
	}

	public override void Complete(Exception? exception = null)
	{
	}
}
