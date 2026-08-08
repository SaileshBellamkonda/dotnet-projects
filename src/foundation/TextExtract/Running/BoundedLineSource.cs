// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.TextExtract.Running;

/// <summary>
/// Splits what a reader delivers into lines, reading it in chunks, and refuses a line as soon as it is longer than the line limit
/// or than what is left of the input limit after its terminator, without holding the rest of it.
/// </summary>
/// <remarks>
/// <para>
/// The lines end as those of <see cref="TextReader.ReadLine"/> do: at LF, CR LF or a lone CR, with no empty line after a final
/// terminator. Every line counts its length plus one against the input limit, whatever its terminator. What is left for a line is
/// what is left of the input limit after the one character counted for its terminator. A line longer than that, when that
/// remainder is not larger than the line limit, is refused for the input limit; any other line over the line limit is refused for
/// the line limit. The outcome does not depend on how the reader delivers its characters.
/// </para>
/// <para>
/// The reader is read through <see cref="TextReader.Read(char[], int, int)"/> and
/// <see cref="TextReader.ReadAsync(Memory{char}, CancellationToken)"/> for at most <see cref="CHUNK_CHARS"/> characters at a time,
/// so it is consumed at most that far past the line that ends reading. A line is returned as soon as its terminator is there, so
/// the reader is not read ahead of what a line needs: a CR ends its line at once, and an LF that follows it is dropped when it
/// arrives. Once a read has returned a character, the end of the reader is the first read that returns none.
/// </para>
/// <para>
/// A reader may override only the reading of lines, and then every read of characters returns none. So when the very first read
/// returns none, the reader is asked for a line instead, through <see cref="TextReader.ReadLine"/> or
/// <see cref="TextReader.ReadLineAsync(CancellationToken)"/>. When it gives one, the further lines are taken from it in the same
/// way, with the same limits, count and refusals; such a line is held in full by the reader before it can be refused. When it
/// gives none, the reader has no line.
/// </para>
/// <para>
/// One instance serves one run on one thread. Its buffer is rented from the shared array pool and cleared when it is returned, so
/// <see cref="Dispose"/> must be called. The reader belongs to the caller and is not disposed.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The reader belongs to the caller, who keeps it open.")]
internal sealed class BoundedLineSource : IDisposable
{
	/// <summary>
	/// The largest number of characters asked of the reader at a time.
	/// </summary>
	internal const int CHUNK_CHARS = 4096;

	private readonly TextReader _reader;
	private readonly ExtractLimits _limits;
	private char[] _buffer;

	/// <summary>
	/// The position of the first character of the buffer that no line has taken.
	/// </summary>
	private int _start;

	/// <summary>
	/// The position after the last character of the buffer.
	/// </summary>
	private int _end;

	/// <summary>
	/// The position up to which no terminator was found, so that a line spread over several reads is searched once.
	/// </summary>
	private int _scanned;

	private long _inputChars;
	private bool _isAfterCarriageReturn;
	private bool _isReaderAtEnd;

	/// <summary>
	/// Whether the first read of characters returned none, so that the reader is asked for its lines instead.
	/// </summary>
	private bool _isReadByLine;

	private bool _disposed;

	/// <summary>
	/// Initializes a source over a reader.
	/// </summary>
	/// <param name="reader">The reader to read; it is not disposed.</param>
	/// <param name="limits">The validated extraction limits.</param>
	internal BoundedLineSource(TextReader reader, ExtractLimits limits)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(limits);

		_reader = reader;
		_limits = limits;
		_buffer = ArrayPool<char>.Shared.Rent(CHUNK_CHARS);
	}

	/// <summary>
	/// What a read of the source found.
	/// </summary>
	internal enum Outcome
	{
		/// <summary>
		/// Nothing yet: more characters of the reader are needed. A read of the source never returns it.
		/// </summary>
		None = 0,

		/// <summary>
		/// A line, which <see cref="Line"/> holds.
		/// </summary>
		Line = 1,

		/// <summary>
		/// The reader has no further line.
		/// </summary>
		End = 2,

		/// <summary>
		/// The next line is longer than the line limit.
		/// </summary>
		LineTooLong = 3,

		/// <summary>
		/// The next line takes the count of the input over the input limit.
		/// </summary>
		InputTooLarge = 4,
	}

	/// <summary>
	/// Gets the line that the last <see cref="Outcome.Line"/> found, without its terminator.
	/// </summary>
	internal string Line { get; private set; } = string.Empty;

	/// <summary>
	/// Reads the next line.
	/// </summary>
	/// <returns>
	/// <see cref="Outcome.Line"/> with the line in <see cref="Line"/>, <see cref="Outcome.End"/>, or the limit that refuses the next
	/// line. After a refusal the source is not read again.
	/// </returns>
	internal Outcome Read()
	{
		Outcome outcome = Scan();
		while (outcome == Outcome.None)
		{
			if (_isReadByLine)
			{
				return AcceptWholeLine(_reader.ReadLine());
			}

			int count = MakeRoom();
			Accept(_reader.Read(_buffer, _end, count));
			outcome = Scan();
		}

		return outcome;
	}

	/// <summary>
	/// Reads the next line, reading the reader asynchronously when the line is not in the buffer yet.
	/// </summary>
	/// <param name="cancellationToken">The token handed to the reader.</param>
	/// <returns>A task with the outcome of <see cref="Read"/>.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter, which the
	/// reader observes. A line that the buffer already holds completes at once, without reading the reader.
	/// </para>
	/// </remarks>
	internal ValueTask<Outcome> ReadAsync(CancellationToken cancellationToken = default)
	{
		Outcome outcome = Scan();
		return outcome == Outcome.None ? FillAsync(cancellationToken) : new ValueTask<Outcome>(outcome);
	}

	/// <summary>
	/// Returns the buffer to the array pool, cleared.
	/// </summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		ArrayPool<char>.Shared.Return(_buffer, clearArray: true);
		_buffer = [];
	}

	private async ValueTask<Outcome> FillAsync(CancellationToken cancellationToken)
	{
		Outcome outcome;
		do
		{
			if (_isReadByLine)
			{
				return AcceptWholeLine(await _reader.ReadLineAsync(cancellationToken).ConfigureAwait(false));
			}

			int count = MakeRoom();
			Accept(await _reader.ReadAsync(_buffer.AsMemory(_end, count), cancellationToken).ConfigureAwait(false));
			outcome = Scan();
		}
		while (outcome == Outcome.None);

		return outcome;
	}

	/// <summary>
	/// Takes the next line out of the buffer, or refuses it, as far as the characters read allow.
	/// </summary>
	/// <returns>The outcome, or <see cref="Outcome.None"/> when more characters are needed.</returns>
	private Outcome Scan()
	{
		if (_isAfterCarriageReturn && _start < _end)
		{
			_isAfterCarriageReturn = false;
			if (_buffer[_start] == '\n')
			{
				_start++;
				_scanned = _start;
			}
		}

		int offset = _buffer.AsSpan(_scanned, _end - _scanned).IndexOfAny('\r', '\n');
		int lineEnd = offset < 0 ? _end : _scanned + offset;
		int length = lineEnd - _start;

		// There is a line when a terminator ends it, empty or not, or when characters wait for one.
		long inputLeft = _limits.MaxInputChars - _inputChars - 1L;
		if ((offset >= 0 || length > 0) && length > Math.Min(inputLeft, _limits.MaxLineChars))
		{
			return Refuse(inputLeft);
		}

		if (offset >= 0)
		{
			_isAfterCarriageReturn = _buffer[lineEnd] == '\r';
			return Take(lineEnd, lineEnd + 1);
		}

		_scanned = _end;
		if (!_isReaderAtEnd)
		{
			return Outcome.None;
		}

		return length > 0 ? Take(_end, _end) : Outcome.End;
	}

	/// <summary>
	/// Names the limit that refuses a line longer than what is left of the input limit or than the line limit.
	/// </summary>
	/// <param name="inputLeft">What is left of the input limit after the one character counted for the terminator of the line.</param>
	/// <returns><see cref="Outcome.InputTooLarge"/> or <see cref="Outcome.LineTooLong"/>.</returns>
	private Outcome Refuse(long inputLeft) =>
		inputLeft <= _limits.MaxLineChars ? Outcome.InputTooLarge : Outcome.LineTooLong;

	/// <summary>
	/// Takes or refuses a line that the reader itself split, with the limits and the count of a line split from the buffer.
	/// </summary>
	/// <param name="line">The line the reader gave, or <see langword="null"/> when it has no further line.</param>
	/// <returns>The outcome, which is never <see cref="Outcome.None"/>.</returns>
	private Outcome AcceptWholeLine(string? line)
	{
		if (line is null)
		{
			return Outcome.End;
		}

		long inputLeft = _limits.MaxInputChars - _inputChars - 1L;
		if (line.Length > Math.Min(inputLeft, _limits.MaxLineChars))
		{
			return Refuse(inputLeft);
		}

		Line = line;
		_inputChars += line.Length + 1L;
		return Outcome.Line;
	}

	private Outcome Take(int lineEnd, int next)
	{
		Line = new string(_buffer, _start, lineEnd - _start);
		_inputChars += Line.Length + 1L;
		_start = next;
		_scanned = next;
		return Outcome.Line;
	}

	/// <summary>
	/// Moves the characters that wait for their terminator to the front of the buffer, and takes a larger buffer when they fill it.
	/// </summary>
	/// <returns>The number of characters to ask of the reader, at least one and at most <see cref="CHUNK_CHARS"/>.</returns>
	private int MakeRoom()
	{
		if (_start > 0)
		{
			_buffer.AsSpan(_start, _end - _start).CopyTo(_buffer);
			_end -= _start;
			_scanned -= _start;
			_start = 0;
		}

		if (_end == _buffer.Length)
		{
			char[] larger = ArrayPool<char>.Shared.Rent((int)Math.Min(_buffer.Length * 2L, Array.MaxLength));
			_buffer.AsSpan(0, _end).CopyTo(larger);
			ArrayPool<char>.Shared.Return(_buffer, clearArray: true);
			_buffer = larger;
		}

		return Math.Min(CHUNK_CHARS, _buffer.Length - _end);
	}

	private void Accept(int count)
	{
		if (count > 0)
		{
			_end += count;
		}
		else if (_end == 0 && _inputChars == 0)
		{
			// Nothing was ever delivered: the buffer is empty and no line was taken from it.
			_isReadByLine = true;
		}
		else
		{
			_isReaderAtEnd = true;
		}
	}
}
