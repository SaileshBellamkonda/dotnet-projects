// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Writes records as CSV: a header with the column names in order, then one line for each record, every line ending with a line
/// feed.
/// </summary>
/// <remarks>
/// <para>
/// Cells are quoted as RFC 4180 does: a cell that holds a comma, a double quote or a line break is enclosed in double quotes, and a
/// double quote inside it is doubled. The items of a list cell are joined by a line feed inside one quoted cell. A typed cell is its
/// canonical text, and empty when it has no typed value, as the JSON form leaves its key out.
/// </para>
/// <para>
/// A spreadsheet runs a cell as a formula when it starts with <c>=</c>, <c>+</c>, <c>-</c> or <c>@</c> (a leading tab or carriage
/// return can hide one), and the text comes from a device. Such a cell, a column name included, is written with a leading single
/// quote. A typed value of an <c>int</c> or a <c>decimal</c> column is exempt, so that a negative number stays a number.
/// </para>
/// </remarks>
internal static class RecordCsvWriter
{
	private const char QUOTE = '"';

	private const char FORMULA_GUARD = '\'';

	private static readonly System.Buffers.SearchValues<char> _special = System.Buffers.SearchValues.Create(",\"\r\n");

	private static readonly System.Buffers.SearchValues<char> _formulaStarts = System.Buffers.SearchValues.Create("=+-@\t\r");

	/// <summary>
	/// Renders the header and the records.
	/// </summary>
	/// <param name="columns">The columns, in the order of the cells of a record.</param>
	/// <param name="records">The records.</param>
	/// <returns>The text.</returns>
	internal static string Render(IReadOnlyList<ColumnDefinition> columns, IReadOnlyList<ExtractRecord> records)
	{
		ArgumentNullException.ThrowIfNull(columns);
		ArgumentNullException.ThrowIfNull(records);

		StringBuilder builder = new();
		for (int i = 0; i < columns.Count; i++)
		{
			AppendCell(builder, i, columns[i].Name, false, false);
		}

		builder.Append('\n');
		foreach (ExtractRecord record in records)
		{
			for (int i = 0; i < columns.Count; i++)
			{
				Append(builder, i, columns[i], record[i]);
			}

			builder.Append('\n');
		}

		return builder.ToString();
	}

	private static void Append(StringBuilder builder, int index, ColumnDefinition column, FieldValue value)
	{
		if (column.IsList)
		{
			AppendCell(builder, index, string.Join('\n', value.Items), value.Items.Count > 0, false);
			return;
		}

		bool untyped = column.Type != FieldType.Text && value.Type == FieldType.Text;
		bool number = column.Type is FieldType.Int or FieldType.Decimal && value.Type == column.Type;
		AppendCell(builder, index, untyped ? string.Empty : value.Canonical, false, number);
	}

	private static void AppendCell(StringBuilder builder, int index, string text, bool alwaysQuote, bool number)
	{
		if (index > 0)
		{
			builder.Append(',');
		}

		if (!number && text.Length > 0 && _formulaStarts.Contains(text[0]))
		{
			text = FORMULA_GUARD + text;
		}

		if (!alwaysQuote && !text.AsSpan().ContainsAny(_special))
		{
			builder.Append(text);
			return;
		}

		builder.Append(QUOTE).Append(text.Replace("\"", "\"\"", StringComparison.Ordinal)).Append(QUOTE);
	}
}
