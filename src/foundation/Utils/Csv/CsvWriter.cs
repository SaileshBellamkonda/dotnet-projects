// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Utils.Csv;

/// <summary>Writes RFC 4180 content row by row, within the limits of its options.</summary>
/// <remarks>
/// <para>
/// Every row ends with CRLF. A field is quoted when it holds the delimiter, a quotation mark or a line break, or starts
/// or ends with a space or a tab. With formula escaping, a comma, a semicolon or a tab gets a field quoted too, whatever
/// the delimiter, as a spreadsheet may split on any of them. A row past a limit is refused before any of it is built or
/// written.
/// </para>
/// <para>
/// The writer neither flushes nor disposes the target and is not safe for concurrent use. After a failed or cancelled
/// write to the target it cannot go on.
/// </para>
/// </remarks>
public sealed class CsvWriter
{
	private const char FormulaPrefix = '\'';

	// The last four are the full-width forms of = + - @, which a spreadsheet may take for them
	private static readonly SearchValues<char> FormulaStarts = SearchValues.Create("=+-@\t\r\n\uFF1D\uFF0B\uFF0D\uFF20");

	private readonly TextWriter _writer;
	private readonly CsvWriterOptions _options;
	private readonly SearchValues<char> _quoted;
	private readonly StringBuilder _row = new();
	private long _rows;
	private long _contentLength;
	private bool _faulted;

	/// <summary>Initializes a new instance of the <see cref="CsvWriter"/> class.</summary>
	/// <param name="writer">The target of the content.</param>
	/// <param name="options">The dialect and the limits, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="writer"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the delimiter is a quotation mark or a line break.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit is not positive.</exception>
	public CsvWriter(TextWriter writer, CsvWriterOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(writer);

		_writer = writer;
		_options = options ?? new();
		_options.Validate();
		ReadOnlySpan<char> splitting = _options.EscapeFormulas ? ",;\t" : "";
		_quoted = SearchValues.Create([_options.Delimiter, '"', '\r', '\n', .. splitting]);
	}

	/// <summary>Writes one row.</summary>
	/// <param name="fields">The fields; <see langword="null"/> is written as an empty field.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="fields"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="fields"/> is empty.</exception>
	/// <exception cref="CsvException">Thrown when the row passes a limit.</exception>
	/// <exception cref="InvalidOperationException">Thrown when an earlier write failed.</exception>
	public ValueTask WriteRowAsync(IReadOnlyList<string?> fields, CancellationToken cancellationToken = default) =>
		WriteRowAsync(fields, verbatimColumns: null, cancellationToken);

	/// <summary>Writes one row of which some columns are not text and keep their first character.</summary>
	/// <param name="fields">The fields; <see langword="null"/> is written as an empty field.</param>
	/// <param name="verbatimColumns">
	/// The zero-based columns that are never prefixed, such as numbers the caller formatted itself, or
	/// <see langword="null"/> for none. A column that holds text from outside must not be named.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="fields"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="fields"/> is empty.</exception>
	/// <exception cref="CsvException">Thrown when the row passes a limit.</exception>
	/// <exception cref="InvalidOperationException">Thrown when an earlier write failed.</exception>
	public async ValueTask WriteRowAsync(IReadOnlyList<string?> fields, IReadOnlySet<int>? verbatimColumns, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(fields);
		if (fields.Count == 0)
		{
			// It would read back as a row with one empty field.
			throw new ArgumentException("A row needs at least one field.", nameof(fields));
		}

		cancellationToken.ThrowIfCancellationRequested();
		if (_faulted)
		{
			throw new InvalidOperationException("An earlier write failed, so the writer cannot go on.");
		}

		long rowLength = Measure(fields, verbatimColumns);

		_row.Clear();
		for (int column = 0; column < fields.Count; column++)
		{
			if (column > 0)
			{
				_row.Append(_options.Delimiter);
			}

			AppendField(fields[column] ?? "", IsPrefixed(fields[column], column, verbatimColumns));
		}

		_row.Append("\r\n");

		_faulted = true;
		await _writer.WriteAsync(_row, cancellationToken).ConfigureAwait(false);
		_faulted = false;

		_rows++;
		_contentLength += rowLength + 2;
	}

	/// <summary>Gives the length of the row as it would be written, without its line break, and refuses one past a limit.</summary>
	private long Measure(IReadOnlyList<string?> fields, IReadOnlySet<int>? verbatimColumns)
	{
		if (_rows >= _options.MaxRowCount)
		{
			throw Refuse(CsvError.TooManyRows);
		}

		if (fields.Count > _options.MaxFieldCount)
		{
			throw Refuse(CsvError.TooManyFields);
		}

		long rowLength = fields.Count - 1;
		for (int column = 0; column < fields.Count; column++)
		{
			string field = fields[column] ?? "";
			int prefix = IsPrefixed(field, column, verbatimColumns) ? 1 : 0;
			if (field.Length + prefix > _options.MaxFieldLength)
			{
				throw Refuse(CsvError.FieldTooLong);
			}

			rowLength += field.Length + prefix;
			if (NeedsQuotes(field))
			{
				rowLength += field.AsSpan().Count('"') + 2;
			}

			if (rowLength > _options.MaxRowLength)
			{
				throw Refuse(CsvError.RowTooLong);
			}
		}

		return rowLength + 2 > _options.MaxContentLength - _contentLength ? throw Refuse(CsvError.ContentTooLong) : rowLength;
	}

	private bool IsPrefixed(string? field, int column, IReadOnlySet<int>? verbatimColumns) =>
		_options.EscapeFormulas
		&& !string.IsNullOrEmpty(field)
		&& FormulaStarts.Contains(field[0])
		&& verbatimColumns?.Contains(column) != true;

	// The blanks and the byte order mark are quoted so that a reader keeps them.
	private bool NeedsQuotes(string field) =>
		field.AsSpan().ContainsAny(_quoted)
		|| field is [' ' or '\t' or '\uFEFF', ..]
		|| field is [.., ' ' or '\t'];

	private void AppendField(string field, bool prefixed)
	{
		bool quoted = NeedsQuotes(field);
		if (quoted)
		{
			_row.Append('"');
		}

		if (prefixed)
		{
			_row.Append(FormulaPrefix);
		}

		int start = _row.Length;
		_row.Append(field);

		if (quoted)
		{
			_row.Replace("\"", "\"\"", start, field.Length);
			_row.Append('"');
		}
	}

	private CsvException Refuse(CsvError reason) => new(reason, _rows + 1);
}
