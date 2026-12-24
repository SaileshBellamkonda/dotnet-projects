// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Reads the CSV form of a lifecycle file: a header row of column names, then one row per model.
/// </summary>
/// <remarks>
/// <para>
/// The syntax is that of RFC 4180, lenient only about line breaks: a record ends at CRLF, LF or CR, and a quoted field may hold commas, line breaks and a quote written twice. A line with nothing on it is skipped, spaces belong
/// to their field, and the text is strict UTF-8. A quote inside an unquoted field, text after a closing quote, a quote that is never closed, and a header with a column that is unknown or repeated or without <c>manufacturer</c>
/// and <c>model</c> fail the file. A row with another number of fields than the header costs only that row.
/// </para>
/// <para>
/// A file of nothing but commas is inside every size limit, so no row stores more cells than it can use: the header as many as there are members, a row as many as the header. The others are read and counted.
/// </para>
/// </remarks>
internal static class LifecycleFileCsv
{
	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Reads the rows of a CSV lifecycle file.</summary>
	/// <param name="content">The bytes of the file, without a byte order mark and not blank.</param>
	/// <param name="rows">Receives the rows.</param>
	/// <param name="cancellationToken">A token to observe between rows.</param>
	/// <exception cref="InvalidDataException">The file is over a limit or is not valid; the message is fixed text.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	internal static void Read(ReadOnlyMemory<byte> content, LifecycleFileRows rows, CancellationToken cancellationToken)
	{
		RowReader reader = new(Decode(content.Span));
		List<string> cells = [];

		// The text is not blank, so it holds a row: the header.
		_ = reader.TryReadRow(cells, LifecycleFileRow.Members.Count, out int count, out int longest);
		int[] columns = count <= LifecycleFileRow.Members.Count ? ReadHeader(cells) : throw Invalid();

		while (reader.TryReadRow(cells, columns.Length, out count, out longest))
		{
			cancellationToken.ThrowIfCancellationRequested();

			rows.RequireRoomForOneMore();
			rows.RequireShortEnough(longest);
			if (count != columns.Length)
			{
				rows.Skip(SkippedLifecycleRowReason.Unreadable);
				continue;
			}

			string?[] values = new string?[LifecycleFileRow.Members.Count];
			for (int index = 0; index < columns.Length; index++)
			{
				values[columns[index]] = cells[index];
			}

			rows.Add(LifecycleFileRow.FromCells(values));
		}
	}

	private static string Decode(ReadOnlySpan<byte> bytes)
	{
		try
		{
			return _utf8.GetString(bytes);
		}
		catch (DecoderFallbackException)
		{
			throw Invalid();
		}
	}

	/// <summary>Reads the header: for each column the index of its member in <see cref="LifecycleFileRow.Members"/>.</summary>
	private static int[] ReadHeader(List<string> cells)
	{
		int[] columns = new int[cells.Count];
		HashSet<int> seen = [];
		for (int index = 0; index < columns.Length; index++)
		{
			int member = IndexOfMember(cells[index]);
			if (member < 0 || !seen.Add(member))
			{
				throw Invalid();
			}

			columns[index] = member;
		}

		return seen.Contains(IndexOfMember("manufacturer")) && seen.Contains(IndexOfMember("model")) ? columns : throw Invalid();
	}

	private static int IndexOfMember(string name)
	{
		for (int index = 0; index < LifecycleFileRow.Members.Count; index++)
		{
			if (string.Equals(LifecycleFileRow.Members[index], name, StringComparison.OrdinalIgnoreCase))
			{
				return index;
			}
		}

		return -1;
	}

	private static InvalidDataException Invalid() => new(FileDeviceLifecycleSource.INVALID_FILE_MESSAGE);

	/// <summary>Reads the records of a CSV text, one row at a time.</summary>
	/// <param name="text">The text.</param>
	private sealed class RowReader(string text)
	{
		private readonly StringBuilder _field = new();

		private int _position;

		/// <summary>Reads the next row, skipping lines with nothing on them.</summary>
		/// <param name="row">The list that receives the first fields; it is cleared first.</param>
		/// <param name="kept">The most fields to store; the ones after them are read and counted only.</param>
		/// <param name="count">The number of fields of the row.</param>
		/// <param name="longest">The length of its longest field.</param>
		/// <returns><see langword="true"/> when a row was read, <see langword="false"/> at the end of the text.</returns>
		/// <exception cref="InvalidDataException">The text is not valid CSV.</exception>
		internal bool TryReadRow(List<string> row, int kept, out int count, out int longest)
		{
			row.Clear();
			count = 0;
			longest = 0;
			while (_position < text.Length && text[_position] is '\r' or '\n')
			{
				SkipLineBreak();
			}

			if (_position >= text.Length)
			{
				return false;
			}

			while (true)
			{
				ReadField();
				count++;
				longest = Math.Max(longest, _field.Length);
				if (row.Count < kept)
				{
					row.Add(_field.ToString());
				}

				if (_position >= text.Length)
				{
					return true;
				}

				if (text[_position] != ',')
				{
					SkipLineBreak();
					return true;
				}

				_position++;
			}
		}

		private void ReadField()
		{
			_field.Clear();
			if (_position < text.Length && text[_position] == '"')
			{
				_position++;
				ReadQuoted();
			}
			else
			{
				ReadUnquoted();
			}
		}

		private void ReadUnquoted()
		{
			while (_position < text.Length && text[_position] is not (',' or '\r' or '\n'))
			{
				if (text[_position] == '"')
				{
					throw Invalid();
				}

				_ = _field.Append(text[_position++]);
			}
		}

		private void ReadQuoted()
		{
			while (true)
			{
				if (_position >= text.Length)
				{
					throw Invalid();
				}

				char character = text[_position++];
				if (character != '"')
				{
					_ = _field.Append(character);
				}
				else if (_position < text.Length && text[_position] == '"')
				{
					_ = _field.Append('"');
					_position++;
				}
				else if (_position < text.Length && text[_position] is not (',' or '\r' or '\n'))
				{
					throw Invalid();
				}
				else
				{
					return;
				}
			}
		}

		private void SkipLineBreak()
		{
			if (text[_position] == '\r' && _position + 1 < text.Length && text[_position + 1] == '\n')
			{
				_position++;
			}

			_position++;
		}
	}
}
