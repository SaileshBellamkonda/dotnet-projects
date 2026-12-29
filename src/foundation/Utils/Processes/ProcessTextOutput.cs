// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Utils.Processes;

/// <summary>Keeps the first characters of an output, decoded as UTF-8.</summary>
/// <param name="maxLength">The largest number of characters kept.</param>
internal sealed class ProcessTextOutput(int maxLength) : ProcessOutput
{
	private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
	private readonly char[] _characters = new char[Encoding.UTF8.GetMaxCharCount(BUFFER_SIZE)];
	private readonly StringBuilder _text = new();

	/// <inheritdoc/>
	public override string Text => _text.ToString();

	/// <inheritdoc/>
	protected override ValueTask StoreAsync(ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
	{
		Append(_decoder.GetChars(bytes.Span, _characters, flush: false));
		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	protected override void Complete() => Append(_decoder.GetChars([], _characters, flush: true));

	private void Append(int count)
	{
		if (Truncated || count == 0)
		{
			return;
		}

		int kept = Math.Min(count, maxLength - _text.Length);
		_ = _text.Append(_characters, 0, kept);
		if (kept == count)
		{
			return;
		}

		Truncated = true;
		if (_text.Length > 0 && char.IsHighSurrogate(_text[^1]))
		{
			_text.Length--;
		}
	}
}
