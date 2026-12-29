// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Csv;

/// <summary>Reads RFC 4180 content row by row, within the limits of its options.</summary>
/// <remarks>
/// <para>
/// A row ends with CRLF, LF or CR, and the last one needs no line break. An empty line is a row with one empty field. A
/// quotation mark may only open a field, and a byte order mark at the start is dropped.
/// </para>
/// <para>
/// Only the current row and a small buffer are held, and a limit is checked before the character that passes it is kept.
/// Rows may differ in their number of fields. After a failed or cancelled read the reader cannot go on. It does not
/// dispose the source and is not safe for concurrent use.
/// </para>
/// </remarks>
public sealed class CsvReader
{
	private readonly TextReader _reader;
	private readonly CsvReaderOptions _options;
	private readonly char[] _buffer = new char[4_096];
	private readonly StringBuilder _field = new();
	private readonly List<string> _fields = [];
	private IReadOnlyList<string>? _header;
	private State _state;
	private int _position;
	private int _length;
	private int _rowLength;
	private long _contentLength;
	private long _records;
	private long _rows;
	private bool _started;
	private bool _skipLineFeed;
	private bool _headerRead;
	private bool _faulted;

	/// <summary>Initializes a new instance of the <see cref="CsvReader"/> class.</summary>
	/// <param name="reader">The source of the content.</param>
	/// <param name="options">The dialect and the limits, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="reader"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the delimiter is a quotation mark or a line break.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit is not positive.</exception>
	public CsvReader(TextReader reader, CsvReaderOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(reader);

		_reader = reader;
		_options = options ?? new();
		_options.Validate();
	}

	private enum State
	{
		FieldStart,
		Unquoted,
		Quoted,
		QuoteInQuoted,
		AfterQuoted,
	}

	/// <summary>Reads the header row, once; later calls give the same row.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the column names, or <see langword="null"/> when
	/// <see cref="CsvReaderOptions.HasHeader"/> is <see langword="false"/> or the content is empty.
	/// </returns>
	/// <exception cref="CsvException">Thrown when the row is not valid or passes a limit.</exception>
	/// <exception cref="InvalidOperationException">Thrown when an earlier read failed.</exception>
	public async ValueTask<IReadOnlyList<string>?> ReadHeaderAsync(CancellationToken cancellationToken = default)
	{
		if (_options.HasHeader && !_headerRead)
		{
			_header = await ReadRecordAsync(isHeader: true, cancellationToken).ConfigureAwait(false);
			_headerRead = true;
		}

		return _header;
	}

	/// <summary>Reads the next row after the header, which is read first when it was not asked for.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the fields, or <see langword="null"/> at the end.</returns>
	/// <exception cref="CsvException">Thrown when the row is not valid or passes a limit.</exception>
	/// <exception cref="InvalidOperationException">Thrown when an earlier read failed.</exception>
	public async ValueTask<IReadOnlyList<string>?> ReadRowAsync(CancellationToken cancellationToken = default)
	{
		await ReadHeaderAsync(cancellationToken).ConfigureAwait(false);
		return await ReadRecordAsync(isHeader: false, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<IReadOnlyList<string>?> ReadRecordAsync(bool isHeader, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (_faulted)
		{
			throw new InvalidOperationException("An earlier read failed, so the reader cannot go on.");
		}

		// Stays set when anything below throws: the position inside the row is lost then.
		_faulted = true;

		if (!await HasDataAsync(cancellationToken).ConfigureAwait(false))
		{
			_faulted = false;
			return null;
		}

		if (_skipLineFeed)
		{
			_skipLineFeed = false;
			if (_buffer[_position] == '\n')
			{
				_position++;
				CountContent();
				if (!await HasDataAsync(cancellationToken).ConfigureAwait(false))
				{
					_faulted = false;
					return null;
				}
			}
		}

		_records++;
		if (!isHeader && ++_rows > _options.MaxRowCount)
		{
			throw Refuse(CsvError.TooManyRows);
		}

		_fields.Clear();
		_field.Clear();
		_state = State.FieldStart;
		_rowLength = 0;

		while (true)
		{
			if (_position == _length && !await HasDataAsync(cancellationToken).ConfigureAwait(false))
			{
				if (_state == State.Quoted)
				{
					throw Refuse(CsvError.UnterminatedQuotedField);
				}

				EndField();
				break;
			}

			if (Consume(_buffer[_position++]))
			{
				break;
			}
		}

		_faulted = false;
		return _fields.ToArray();
	}

	private async ValueTask<bool> HasDataAsync(CancellationToken cancellationToken)
	{
		while (_position == _length)
		{
			_length = await _reader.ReadAsync(_buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
			_position = 0;
			if (_length == 0)
			{
				return false;
			}

			if (!_started)
			{
				_started = true;
				_position = _buffer[0] == '\uFEFF' ? 1 : 0;
			}
		}

		return true;
	}

	/// <summary>Takes one character of the current row and tells whether it ended the row.</summary>
	private bool Consume(char character)
	{
		CountContent();
		bool lineBreak = character is '\r' or '\n';
		if ((!lineBreak || _state == State.Quoted) && ++_rowLength > _options.MaxRowLength)
		{
			throw Refuse(CsvError.RowTooLong);
		}

		if (_state == State.Quoted)
		{
			if (character == '"')
			{
				_state = State.QuoteInQuoted;
			}
			else
			{
				Append(character);
			}

			return false;
		}

		if (_state == State.QuoteInQuoted && character == '"')
		{
			Append(character);
			_state = State.Quoted;
			return false;
		}

		if (character == _options.Delimiter)
		{
			EndField();
			if (_fields.Count >= _options.MaxFieldCount)
			{
				throw Refuse(CsvError.TooManyFields);
			}

			_state = State.FieldStart;
			return false;
		}

		if (lineBreak)
		{
			EndField();
			_skipLineFeed = character == '\r';
			return true;
		}

		switch (_state)
		{
			case State.FieldStart when character == '"':
				// Blanks before the quote were never kept, so the field is still empty here.
				_state = State.Quoted;
				break;

			case State.FieldStart when IsTrimmed(character):
				break;

			case State.FieldStart:
			case State.Unquoted:
				if (character == '"')
				{
					throw Refuse(CsvError.UnexpectedQuote);
				}

				Append(character);
				_state = State.Unquoted;
				break;

			default:
				if (!IsTrimmed(character))
				{
					throw Refuse(CsvError.TextAfterClosingQuote);
				}

				_state = State.AfterQuoted;
				break;
		}

		return false;
	}

	private void CountContent()
	{
		if (++_contentLength > _options.MaxContentLength)
		{
			throw Refuse(CsvError.ContentTooLong);
		}
	}

	private bool IsTrimmed(char character) => _options.Trim && character is ' ' or '\t' && character != _options.Delimiter;

	private void Append(char character)
	{
		if (_field.Length >= _options.MaxFieldLength)
		{
			throw Refuse(CsvError.FieldTooLong);
		}

		_field.Append(character);
	}

	private void EndField()
	{
		int length = _field.Length;
		if (_state == State.Unquoted)
		{
			while (length > 0 && IsTrimmed(_field[length - 1]))
			{
				length--;
			}
		}

		_fields.Add(_field.ToString(0, length));
		_field.Clear();
	}

	private CsvException Refuse(CsvError reason) => new(reason, Math.Max(_records, 1));
}
