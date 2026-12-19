// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Reads one transcript file entry by entry, so that a transcript of any size is read in constant memory.
/// </summary>
/// <remarks>
/// <para>
/// The reader owns the text reader it is opened with and disposes it with <see cref="DisposeAsync"/>. The header is read when the reader is opened, so <see cref="Session"/> is known at once; the entries are read
/// while <see cref="ReadEntriesAsync"/> is enumerated, once. The memory held is one line (at most about eight million characters, which is more than the largest entry the sink writes) and a small buffer. The rules of the format
/// and the refusals are those of <see cref="TranscriptReader"/>; because the entries are not collected, a rule that is broken late in the file is raised when the enumeration gets there, after the entries before it were
/// yielded.
/// </para>
/// <para>
/// An instance reads one file. It is not thread-safe.
/// </para>
/// </remarks>
/// <seealso cref="TranscriptReader"/>
/// <seealso cref="SessionRecording"/>
public sealed class TranscriptStreamReader : IAsyncDisposable
{
	private const int BUFFER_CHARS = 8192;

	private const int INITIAL_LINE_CHARS = 256;

	private readonly LineReader _lines;

	private bool _started;

	private bool _isTruncated;

	private bool _disposed;

	private TranscriptStreamReader(LineReader lines, TranscriptSessionInfo session, int segment)
	{
		_lines = lines;
		Session = session;
		Segment = segment;
	}

	/// <summary>Gets what the header of the file says about the session.</summary>
	/// <value>The identifier, the device type and the kind of conversation.</value>
	public TranscriptSessionInfo Session { get; }

	/// <summary>Gets a value that says whether the file ended with the size-limit marker.</summary>
	/// <value><see langword="true"/> once the enumeration of the entries has read the end marker; <see langword="false"/> before that and for a file without one.</value>
	public bool IsTruncated => _isTruncated;

	/// <summary>Gets the number of the segment that the header of the file states.</summary>
	/// <value>A number from one.</value>
	internal int Segment { get; }

	/// <summary>Opens a transcript file and reads its header.</summary>
	/// <param name="reader">The reader, positioned at the header line. The returned instance owns it and disposes it; so does a call that is refused or canceled.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the reader of the entries.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">The header is missing or does not follow the format; the message is fixed text.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public static ValueTask<TranscriptStreamReader> OpenAsync(TextReader reader, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(reader);

		return OpenCoreAsync(reader, ownsReader: true, cancellationToken);
	}

	/// <summary>Opens a transcript file and reads its header.</summary>
	/// <param name="reader">The reader, positioned at the header line.</param>
	/// <param name="ownsReader">Whether the returned instance disposes the reader. A call that fails disposes it when it is owned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the reader of the entries.</returns>
	internal static async ValueTask<TranscriptStreamReader> OpenCoreAsync(TextReader reader, bool ownsReader, CancellationToken cancellationToken)
	{
		LineReader lines = new(reader, ownsReader);
		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (!await lines.ReadAsync(cancellationToken).ConfigureAwait(false) || lines.Length == 0)
			{
				throw new InvalidDataException(TranscriptNdjson.NO_HEADER_MESSAGE);
			}

			TranscriptSessionInfo session;
			int segment;
			byte[] bytes = lines.RentUtf8(out int count);
			try
			{
				session = TranscriptNdjson.ParseHeader(bytes.AsMemory(0, count), out segment);
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(bytes);
			}

			return new TranscriptStreamReader(lines, session, segment);
		}
		catch
		{
			// Ownership of the reader passed to this call, so a header that is refused, or a token that is canceled, releases it.
			lines.Release();
			throw;
		}
	}

	/// <summary>Reads the entries of the file, in the order they were written.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A sequence of the entries. It can be enumerated once.</returns>
	/// <exception cref="InvalidOperationException">The entries were already read or are being read.</exception>
	/// <exception cref="ObjectDisposedException">The reader is disposed.</exception>
	/// <exception cref="InvalidDataException">A line does not follow the format; the message is fixed text. The entries before it were yielded.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. Cancellation is observed before each line and while the reader waits for text.
	/// </para>
	/// <para>
	/// Blank lines at the end of the file are ignored. A blank line between two lines, a line after the end marker, and a line the format does not allow are refused.
	/// </para>
	/// </remarks>
	public async IAsyncEnumerable<TranscriptEntry> ReadEntriesAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (_started)
		{
			throw new InvalidOperationException("The entries of a transcript file can be read once.");
		}

		_started = true;
		bool blankSeen = false;
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (!await _lines.ReadAsync(cancellationToken).ConfigureAwait(false))
			{
				yield break;
			}

			if (_lines.Length == 0)
			{
				blankSeen = true;
				continue;
			}

			if (_isTruncated)
			{
				throw new InvalidDataException(TranscriptNdjson.AFTER_END_MESSAGE);
			}

			if (blankSeen)
			{
				throw new InvalidDataException(TranscriptNdjson.BLANK_LINE_MESSAGE);
			}

			TranscriptEntry entry;
			bool isEndMarker;
			byte[] bytes = _lines.RentUtf8(out int count);
			try
			{
				isEndMarker = TranscriptNdjson.ParseEvent(bytes.AsMemory(0, count), Session.Kind, out entry);
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(bytes);
			}

			if (isEndMarker)
			{
				_isTruncated = true;
				continue;
			}

			yield return entry;
		}
	}

	/// <summary>Disposes the text reader the instance was opened with.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the text reader is disposed. Disposing twice does nothing.</returns>
	public ValueTask DisposeAsync()
	{
		if (!_disposed)
		{
			_disposed = true;
			_lines.Release();
		}

		return ValueTask.CompletedTask;
	}

	/// <summary>Splits a text reader into lines without ever holding more than the longest line the format allows.</summary>
	/// <param name="reader">The text reader.</param>
	/// <param name="ownsReader">Whether <see cref="Release"/> disposes the reader.</param>
	private sealed class LineReader(TextReader reader, bool ownsReader)
	{
		private readonly char[] _buffer = new char[BUFFER_CHARS];

		private char[] _line = new char[INITIAL_LINE_CHARS];

		private int _start;

		private int _end;

		private bool _isFirstLine = true;

		private bool _released;

		/// <summary>Gets the length in characters of the line that was read last, without its line end.</summary>
		/// <value>A length from zero (a blank line).</value>
		public int Length { get; private set; }

		/// <summary>Reads the next line.</summary>
		/// <param name="cancellationToken">A token to observe while the reader waits for text.</param>
		/// <returns><see langword="true"/> when a line was read; <see langword="false"/> at the end of the text.</returns>
		/// <exception cref="InvalidDataException">The line is longer than the bound, or the text is not valid UTF-8.</exception>
		public async ValueTask<bool> ReadAsync(CancellationToken cancellationToken)
		{
			Length = 0;
			while (true)
			{
				if (_start == _end)
				{
					int read = await FillAsync(cancellationToken).ConfigureAwait(false);
					if (read == 0)
					{
						// The end of the text ends a last line that has no line end.
						return Length > 0 && Complete();
					}

					_start = 0;
					_end = read;
				}

				int lineEnd = _buffer.AsSpan(_start, _end - _start).IndexOf('\n');
				int take = lineEnd < 0 ? _end - _start : lineEnd;
				Append(_buffer.AsSpan(_start, take));
				_start += take;
				if (lineEnd >= 0)
				{
					_start++;
					return Complete();
				}
			}
		}

		/// <summary>Encodes the line that was read last as UTF-8 into a buffer of the shared pool.</summary>
		/// <param name="count">The number of bytes of the line.</param>
		/// <returns>The buffer, which the caller returns to <see cref="ArrayPool{T}.Shared"/>.</returns>
		public byte[] RentUtf8(out int count)
		{
			ReadOnlySpan<char> line = _line.AsSpan(0, Length);
			count = Encoding.UTF8.GetByteCount(line);
			byte[] bytes = ArrayPool<byte>.Shared.Rent(count);
			_ = Encoding.UTF8.GetBytes(line, bytes);
			return bytes;
		}

		/// <summary>Disposes the text reader when this instance owns it. Calling it twice does nothing.</summary>
		public void Release()
		{
			if (!_released)
			{
				_released = true;
				if (ownsReader)
				{
					reader.Dispose();
				}
			}
		}

		private async ValueTask<int> FillAsync(CancellationToken cancellationToken)
		{
			try
			{
				return await reader.ReadAsync(_buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
			}
			catch (DecoderFallbackException)
			{
				// The message of the exception quotes the bytes that could not be decoded.
				throw new InvalidDataException(TranscriptNdjson.ENCODING_INVALID_MESSAGE);
			}
		}

		private void Append(ReadOnlySpan<char> chunk)
		{
			if (chunk.Length > TranscriptNdjson.MAX_LINE_CHARS - Length)
			{
				throw new InvalidDataException(TranscriptNdjson.LINE_TOO_LONG_MESSAGE);
			}

			int needed = Length + chunk.Length;
			if (needed > _line.Length)
			{
				Array.Resize(ref _line, Math.Min(TranscriptNdjson.MAX_LINE_CHARS, Math.Max(_line.Length * 2, needed)));
			}

			chunk.CopyTo(_line.AsSpan(Length));
			Length = needed;
		}

		/// <summary>Takes the line end off the line that was read: the carriage return of a CRLF, and the byte order mark in front of the first line.</summary>
		/// <returns>Always <see langword="true"/>: a line was read.</returns>
		private bool Complete()
		{
			if (Length > 0 && _line[Length - 1] == '\r')
			{
				Length--;
			}

			if (_isFirstLine)
			{
				_isFirstLine = false;
				if (Length > 0 && _line[0] == '\uFEFF')
				{
					_line.AsSpan(1, Length - 1).CopyTo(_line);
					Length--;
				}
			}

			return true;
		}
	}
}
