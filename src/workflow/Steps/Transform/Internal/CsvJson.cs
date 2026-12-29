// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Transform.Internal;

/// <summary>Maps CSV text to a JSON array and back.</summary>
internal static class CsvJson
{
	private const int MAX_COLUMNS = 1_024;

	/// <summary>Reads CSV text into an array with one object per row, or one array per row without a header.</summary>
	/// <param name="text">The text.</param>
	/// <param name="csv">How to read it.</param>
	/// <param name="maxSize">The most characters that the names and values of the array may come to as JSON.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the reading.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the rows.</returns>
	/// <exception cref="StepFailureException">The options or the text cannot be used, or the rows pass <paramref name="maxSize"/>.</exception>
	public static async Task<JsonArray> ReadAsync(string text, CsvOptionsV1 csv, long maxSize, CancellationToken cancellationToken)
	{
		using StringReader source = new(text);
		CsvReader reader = new(source, new CsvReaderOptions { Delimiter = Delimiter(csv), HasHeader = csv.HasHeader, Trim = csv.Trim });
		try
		{
			IReadOnlyList<string>? header = await reader.ReadHeaderAsync(cancellationToken).ConfigureAwait(false);
			if (header is not null && header.Distinct(StringComparer.Ordinal).Count() != header.Count)
			{
				throw Refusal.Because("The CSV header names a column twice.");
			}

			JsonArray rows = [];
			long size = 0;
			while (await reader.ReadRowAsync(cancellationToken).ConfigureAwait(false) is { } fields)
			{
				if (header is not null && fields.Count != header.Count)
				{
					throw Refusal.Because($"Row {rows.Count + 1} of the CSV content has {fields.Count} fields and the header has {header.Count}.");
				}

				// Counted before the row is built: every object repeats the names of the columns
				size++;
				for (int column = 0; column < fields.Count; column++)
				{
					size += fields[column].Length + (header is null ? 3 : header[column].Length + 5);
				}

				if (size > maxSize)
				{
					throw Refusal.Because($"The CSV content gives a value larger than {maxSize} bytes.");
				}

				rows.Add(header is null ? ToArray(fields) : ToObject(header, fields));
			}

			return rows;
		}
		catch (CsvException exception)
		{
			throw Refusal.Because(exception.Message);
		}
	}

	/// <summary>Writes an array of objects, or an array of arrays, as CSV.</summary>
	/// <param name="stream">Where to write, as UTF-8.</param>
	/// <param name="value">The rows.</param>
	/// <param name="csv">How to write them.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the writing.</param>
	/// <returns>A <see cref="Task"/> that writes the rows.</returns>
	/// <exception cref="StepFailureException">The options cannot be used or the value is not a table.</exception>
	public static async Task WriteAsync(Stream stream, JsonNode? value, CsvOptionsV1 csv, CancellationToken cancellationToken)
	{
		char delimiter = Delimiter(csv);
		if (value is not JsonArray rows)
		{
			throw NotATable();
		}

		bool objects = rows.Count > 0 && rows[0] is JsonObject;
		if (!rows.All(row => objects ? row is JsonObject : row is JsonArray))
		{
			throw NotATable();
		}

		List<string> names = objects ? Columns(rows) : [];
		StreamWriter target = new(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true);
		await using (target.ConfigureAwait(false))
		{
			CsvWriter writer = new(target, new CsvWriterOptions { Delimiter = delimiter, EscapeFormulas = csv.EscapeFormulas });
			try
			{
				if (objects && csv.HasHeader)
				{
					await writer.WriteRowAsync(names, cancellationToken).ConfigureAwait(false);
				}

				foreach (JsonNode? row in rows)
				{
					IReadOnlyList<JsonNode?> cells = row is JsonObject members
						? [.. names.Select(name => members[name])]
						: [.. row!.AsArray()];
					if (cells.Count == 0)
					{
						throw NotATable();
					}

					string?[] fields = new string?[cells.Count];
					HashSet<int> verbatim = [];
					for (int column = 0; column < cells.Count; column++)
					{
						(fields[column], bool isText) = Field(cells[column]);
						if (!isText)
						{
							_ = verbatim.Add(column);
						}
					}

					await writer.WriteRowAsync(fields, verbatim, cancellationToken).ConfigureAwait(false);
				}
			}
			catch (CsvException exception)
			{
				throw Refusal.Because(exception.Message);
			}
		}
	}

	private static StepFailureException NotATable()
		=> Refusal.Because("CSV needs an array of objects or an array of arrays, with at least one column and only plain values in the cells.");

	private static char Delimiter(CsvOptionsV1 csv)
		=> csv.Delimiter is [var delimiter] && delimiter is not ('"' or '\r' or '\n')
			? delimiter
			: throw Refusal.Because("The CSV delimiter must be one character that is not a quotation mark or a line break.");

	private static JsonArray ToArray(IReadOnlyList<string> fields)
	{
		JsonArray row = [];
		foreach (string field in fields)
		{
			row.Add((JsonNode?)JsonValue.Create(field));
		}

		return row;
	}

	private static JsonObject ToObject(IReadOnlyList<string> header, IReadOnlyList<string> fields)
	{
		JsonObject row = [];
		for (int column = 0; column < header.Count; column++)
		{
			row.Add(header[column], JsonValue.Create(fields[column]));
		}

		return row;
	}

	private static List<string> Columns(JsonArray rows)
	{
		List<string> names = [];
		HashSet<string> seen = new(StringComparer.Ordinal);
		foreach (JsonNode? row in rows)
		{
			foreach (KeyValuePair<string, JsonNode?> member in row!.AsObject())
			{
				if (seen.Add(member.Key))
				{
					names.Add(member.Key);
				}
			}

			if (names.Count > MAX_COLUMNS)
			{
				throw Refusal.Because($"CSV cannot hold more than {MAX_COLUMNS} columns.");
			}
		}

		return names.Count > 0 ? names : throw NotATable();
	}

	// Only text can have been typed to look like a formula; a negative number stays a number
	private static (string? Field, bool IsText) Field(JsonNode? cell)
		=> cell?.GetValueKind() switch
		{
			null or JsonValueKind.Null => (null, false),
			JsonValueKind.String => (cell.ToString(), true),
			JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => (cell.ToJsonString(), false),
			_ => throw NotATable(),
		};
}
