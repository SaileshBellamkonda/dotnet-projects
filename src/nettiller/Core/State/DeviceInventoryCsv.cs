// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// Reads an inventory from CSV: a header row of column names, then one row per device.
/// </summary>
/// <remarks>
/// <para>
/// <b>Syntax.</b> The reader follows RFC 4180 and is lenient only about line breaks: a record ends at CRLF, LF or CR, a field may be quoted, and a quoted field may hold commas, line breaks and a quote written twice.
/// A quote inside an unquoted field, text after the closing quote of a quoted field, a quote that is never closed and a row with another number of fields than the header are refused. A line with nothing on it is skipped. Spaces
/// belong to the field and are not trimmed. The text is strict UTF-8, with or without a byte order mark.
/// </para>
/// <para>
/// <b>Columns.</b> The header names the columns, ignoring case and in any order: <c>name</c> and <c>host</c> are required, <c>port</c>, <c>deviceType</c>, <c>credentialDomain</c> and <c>deviceKey</c> are optional, and
/// each attribute is a column <c>attributes.&lt;key&gt;</c> (the key is case-sensitive, and it is checked when the header is read: a key over the length limit or with a control character is refused though
/// every cell of its column is empty). A column that is not part of the format, a column twice and a header without <c>name</c> or <c>host</c> are refused. An empty cell is a missing value; the port is digits only.
/// </para>
/// <para>
/// Every refusal is an <see cref="InvalidDataException"/> with a fixed text from <see cref="FileDeviceInventorySource"/>.
/// </para>
/// </remarks>
internal static class DeviceInventoryCsv
{
	private const string ATTRIBUTE_PREFIX = "attributes.";

	private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>One column of the header: the field it fills and, for an attribute, the key.</summary>
	/// <param name="Field">The field.</param>
	/// <param name="Key">The key of the attribute; empty for the other fields.</param>
	private readonly record struct Column(InventoryField Field, string Key);

	/// <summary>Reads the entries of a CSV inventory.</summary>
	/// <param name="content">The bytes of the file.</param>
	/// <param name="limits">The bounds of the file.</param>
	/// <param name="cancellationToken">A token to observe between rows.</param>
	/// <returns>The entries, in file order; empty for a file with nothing in it or with a header only.</returns>
	/// <exception cref="InvalidDataException">The file is not valid; the message is fixed text.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	internal static List<DeviceInventoryEntry> Parse(ReadOnlyMemory<byte> content, InventoryLimits limits, CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> bytes = InventoryText.WithoutByteOrderMark(content);
		if (InventoryText.IsBlank(bytes.Span))
		{
			return [];
		}

		RowReader reader = new(Decode(bytes.Span));
		List<string> row = [];

		// The text is not blank, so it holds a row: the header.
		_ = reader.TryReadRow(row);
		Column[] columns = ReadHeader(row, limits);

		InventoryEntries entries = new();
		int count = 0;
		while (reader.TryReadRow(row))
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (row.Count != columns.Length)
			{
				throw new InvalidDataException(FileDeviceInventorySource.NOT_VALID_CSV_MESSAGE);
			}

			if (++count > limits.MaxEntries)
			{
				throw new InvalidDataException(FileDeviceInventorySource.TOO_MANY_ENTRIES_MESSAGE);
			}

			entries.Add(ReadEntry(row, columns, limits));
		}

		return entries.Entries;
	}

	private static string Decode(ReadOnlySpan<byte> bytes)
	{
		try
		{
			return _utf8.GetString(bytes);
		}
		catch (DecoderFallbackException)
		{
			throw new InvalidDataException(FileDeviceInventorySource.NOT_VALID_CSV_MESSAGE);
		}
	}

	private static Column[] ReadHeader(List<string> row, InventoryLimits limits)
	{
		Column[] columns = new Column[row.Count];
		HashSet<InventoryField> fields = [];
		HashSet<string> keys = new(StringComparer.Ordinal);
		for (int index = 0; index < columns.Length; index++)
		{
			string cell = row[index];
			if (cell.StartsWith(ATTRIBUTE_PREFIX, StringComparison.OrdinalIgnoreCase))
			{
				string key = cell[ATTRIBUTE_PREFIX.Length..];
				if (key.Length == 0 || !keys.Add(key))
				{
					throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE);
				}

				// The key is checked here as well as where a row uses it, so that a header is refused whether or not a cell of the column has a value.
				InventoryEntryDraft.ValidateAttributeKey(key, limits.MaxFieldChars);

				columns[index] = new Column(InventoryField.Attributes, key);
			}
			else if (InventoryEntryDraft.TryFindField(cell, out InventoryField field) && field != InventoryField.Attributes && fields.Add(field))
			{
				columns[index] = new Column(field, string.Empty);
			}
			else
			{
				throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE);
			}
		}

		if (!fields.Contains(InventoryField.Name) || !fields.Contains(InventoryField.Host))
		{
			throw new InvalidDataException(FileDeviceInventorySource.WRONG_SHAPE_MESSAGE);
		}

		return columns;
	}

	private static DeviceInventoryEntry ReadEntry(List<string> row, Column[] columns, InventoryLimits limits)
	{
		InventoryEntryDraft draft = new(limits.MaxFieldChars);
		for (int index = 0; index < columns.Length; index++)
		{
			string cell = row[index];
			if (cell.Length == 0)
			{
				continue;
			}

			Column column = columns[index];
			switch (column.Field)
			{
				case InventoryField.Port:
					draft.SetPort(ReadPort(cell));
					break;
				case InventoryField.Attributes:
					draft.AddAttribute(column.Key, cell);
					break;
				default:
					draft.SetText(column.Field, cell);
					break;
			}
		}

		return draft.Build();
	}

	private static int ReadPort(string cell) =>
		int.TryParse(cell, NumberStyles.None, CultureInfo.InvariantCulture, out int port) ? port : throw new InvalidDataException(FileDeviceInventorySource.ENTRY_INVALID_MESSAGE);

	/// <summary>Reads the records of a CSV text, one row at a time.</summary>
	/// <param name="text">The text.</param>
	private sealed class RowReader(string text)
	{
		private readonly StringBuilder _field = new();

		private int _position;

		/// <summary>Reads the next row, skipping lines with nothing on them.</summary>
		/// <param name="row">The list that receives the fields; it is cleared first.</param>
		/// <returns><see langword="true"/> when a row was read, <see langword="false"/> at the end of the text.</returns>
		/// <exception cref="InvalidDataException">The text is not valid CSV.</exception>
		internal bool TryReadRow(List<string> row)
		{
			row.Clear();
			while (_position < text.Length && IsLineBreak(text[_position]))
			{
				SkipLineBreak();
			}

			if (_position >= text.Length)
			{
				return false;
			}

			while (true)
			{
				row.Add(ReadField());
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

		private static bool IsLineBreak(char character) => character is '\r' or '\n';

		private string ReadField()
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

			return _field.ToString();
		}

		private void ReadUnquoted()
		{
			while (_position < text.Length && text[_position] is not (',' or '\r' or '\n'))
			{
				if (text[_position] == '"')
				{
					throw new InvalidDataException(FileDeviceInventorySource.NOT_VALID_CSV_MESSAGE);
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
					throw new InvalidDataException(FileDeviceInventorySource.NOT_VALID_CSV_MESSAGE);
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
					throw new InvalidDataException(FileDeviceInventorySource.NOT_VALID_CSV_MESSAGE);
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
