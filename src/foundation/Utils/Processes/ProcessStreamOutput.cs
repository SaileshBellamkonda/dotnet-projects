// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Processes;

/// <summary>Copies the first bytes of an output to a stream.</summary>
/// <param name="target">The stream.</param>
/// <param name="maxBytes">The largest number of bytes written.</param>
internal sealed class ProcessStreamOutput(Stream target, long maxBytes) : ProcessOutput
{
	private long _written;

	/// <inheritdoc/>
	protected override async ValueTask StoreAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
	{
		int kept = (int)Math.Min(bytes.Length, maxBytes - _written);
		if (kept < bytes.Length)
		{
			Truncated = true;
		}

		if (kept > 0)
		{
			await target.WriteAsync(bytes[..kept], cancellationToken).ConfigureAwait(false);
			_written += kept;
		}
	}
}
