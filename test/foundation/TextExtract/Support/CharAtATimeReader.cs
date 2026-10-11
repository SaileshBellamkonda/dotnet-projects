// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Support;

/// <summary>
/// A <see cref="TextReader"/> that hands out one character for each read, synchronously and asynchronously. It proves that an
/// extraction does not depend on how a reader delivers its text: every line is spread over as many reads as it has characters,
/// and a CR LF terminator over two.
/// </summary>
internal sealed class CharAtATimeReader : TextReader
{
	private readonly string _text;
	private int _position;

	/// <summary>Initializes a new instance of the <see cref="CharAtATimeReader"/> class.</summary>
	/// <param name="text">The text to deliver.</param>
	internal CharAtATimeReader(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		_text = text;
	}

	/// <inheritdoc />
	public override int Peek()
	{
		return _position < _text.Length ? _text[_position] : -1;
	}

	/// <inheritdoc />
	public override int Read()
	{
		return _position < _text.Length ? _text[_position++] : -1;
	}

	/// <inheritdoc />
	public override int Read(char[] buffer, int index, int count)
	{
		return ReadOne(buffer.AsSpan(index, count));
	}

	/// <inheritdoc />
	public override int Read(Span<char> buffer)
	{
		return ReadOne(buffer);
	}

	/// <inheritdoc />
	public override Task<int> ReadAsync(char[] buffer, int index, int count)
	{
		return Task.FromResult(ReadOne(buffer.AsSpan(index, count)));
	}

	/// <inheritdoc />
	public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
	{
		return new ValueTask<int>(ReadOne(buffer.Span));
	}

	private int ReadOne(Span<char> destination)
	{
		if (destination.IsEmpty || _position >= _text.Length)
		{
			return 0;
		}

		destination[0] = _text[_position++];
		return 1;
	}
}
