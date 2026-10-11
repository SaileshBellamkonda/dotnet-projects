// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Support;

/// <summary>
/// A <see cref="TextReader"/> over a text that hands out at most one line, terminator included, for each read of characters, so
/// that a test sees which lines were asked for. It counts the lines it has handed out, reports each one to a callback (so that
/// a test can cancel from inside the reader) and records whether it was disposed. A line is counted when its terminator, or the
/// end of the text, has been handed out. What it has not handed out stays readable with <see cref="TextReader.ReadToEnd"/>.
/// </summary>
internal sealed class ObservedReader : TextReader
{
	private readonly StringReader _inner;
	private readonly Action<int>? _onLine;
	private bool _isLineOpen;

	/// <summary>Initializes a new instance of the <see cref="ObservedReader"/> class.</summary>
	/// <param name="text">The text to deliver.</param>
	/// <param name="onLine">Called after a line was handed out, with the number of lines handed out so far; or <see langword="null"/>.</param>
	internal ObservedReader(string text, Action<int>? onLine = null)
	{
		ArgumentNullException.ThrowIfNull(text);
		_inner = new StringReader(text);
		_onLine = onLine;
	}

	/// <summary>Gets the number of lines handed out by the reads of characters.</summary>
	internal int LinesReturned { get; private set; }

	/// <summary>Gets a value indicating whether the reader was disposed.</summary>
	internal bool IsDisposed { get; private set; }

	/// <inheritdoc />
	public override int Read(char[] buffer, int index, int count)
	{
		return Deliver(buffer.AsSpan(index, count));
	}

	/// <inheritdoc />
	public override int Read(Span<char> buffer)
	{
		return Deliver(buffer);
	}

	/// <inheritdoc />
	public override Task<int> ReadAsync(char[] buffer, int index, int count)
	{
		return Task.FromResult(Deliver(buffer.AsSpan(index, count)));
	}

	/// <inheritdoc />
	public override ValueTask<int> ReadAsync(Memory<char> buffer, CancellationToken cancellationToken = default)
	{
		return new ValueTask<int>(Deliver(buffer.Span));
	}

	/// <inheritdoc />
	public override int Peek()
	{
		return _inner.Peek();
	}

	/// <inheritdoc />
	public override int Read()
	{
		return _inner.Read();
	}

	/// <inheritdoc />
	public override string ReadToEnd()
	{
		return _inner.ReadToEnd();
	}

	/// <inheritdoc />
	public override Task<string> ReadToEndAsync()
	{
		return Task.FromResult(_inner.ReadToEnd());
	}

	/// <inheritdoc />
	public override Task<string> ReadToEndAsync(CancellationToken cancellationToken)
	{
		return Task.FromResult(_inner.ReadToEnd());
	}

	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			IsDisposed = true;
			_inner.Dispose();
		}

		base.Dispose(disposing);
	}

	private int Deliver(Span<char> destination)
	{
		int count = 0;
		while (count < destination.Length)
		{
			int next = _inner.Read();
			if (next < 0)
			{
				if (_isLineOpen)
				{
					CompleteLine();
				}

				break;
			}

			char c = (char)next;
			destination[count++] = c;
			_isLineOpen = true;
			if (c == '\n' || (c == '\r' && _inner.Peek() != '\n'))
			{
				CompleteLine();
				break;
			}
		}

		return count;
	}

	private void CompleteLine()
	{
		_isLineOpen = false;
		LinesReturned++;
		_onLine?.Invoke(LinesReturned);
	}
}
