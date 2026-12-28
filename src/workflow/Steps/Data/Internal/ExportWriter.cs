// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections;
using System.Numerics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Data.Internal;

/// <summary>Writes the rows of a sequential reader as CSV or JSON lines, one row at a time and every value the same way under every culture.</summary>
internal static class ExportWriter
{
	/// <summary>The most characters of one value as it is written.</summary>
	public const int MAX_VALUE_LENGTH = 1_048_576;

	/// <summary>The most characters of one row as it is written.</summary>
	public const int MAX_ROW_LENGTH = 4_194_304;

	// Four characters of Base64 for every three bytes
	private const int MAX_BINARY_LENGTH = MAX_VALUE_LENGTH / 4 * 3;

	private const int BUFFER_SIZE = 16_384;

	private static readonly JsonWriterOptions _json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	private enum Kind
	{
		/// <summary>No value.</summary>
		Null,

		/// <summary>Text of the data, which a spreadsheet must not run.</summary>
		Text,

		/// <summary>Text that is formatted here: a string in JSON, taken as it is in CSV.</summary>
		Formatted,

		/// <summary>A JSON value: a number, a boolean, an array or an object.</summary>
		Json,
	}

	private readonly record struct Value(Kind Kind, string? Text);

	// Microsoft.Data.Sqlite ends the process when a stream or a text reader is asked for a computed column beside another column, so its values are
	// taken whole. SQLite holds them whole anyway.
	private static bool ReadsInPieces(DbDataReader reader)
		=> !string.Equals(reader.GetType().Namespace, "Microsoft.Data.Sqlite", StringComparison.Ordinal);

	/// <summary>Writes the first result of the reader.</summary>
	/// <param name="reader">The reader, opened with <see cref="CommandBehavior.SequentialAccess"/>.</param>
	/// <param name="target">Where to write.</param>
	/// <param name="format">The form of the content.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of rows, without the CSV header row.</returns>
	/// <exception cref="StepFailureException">The result has no columns, or it holds something that cannot be written.</exception>
	public static Task<long> WriteAsync(DbDataReader reader, Stream target, DatabaseExportFormat format, CancellationToken cancellationToken)
	{
		if (reader.FieldCount == 0)
		{
			throw new StepFailureException("The command returned no columns, and Database/Export wrote no file.", failureDetails: null);
		}

		string[] names = [.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)];
		return format == DatabaseExportFormat.Csv
			? WriteCsvAsync(reader, names, target, cancellationToken)
			: WriteJsonLinesAsync(reader, names, target, cancellationToken);
	}

	private static async Task<long> WriteCsvAsync(DbDataReader reader, string[] names, Stream target, CancellationToken cancellationToken)
	{
		// The text of a type this writer does not know may follow the culture. The change ends with this method.
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

		// Not disposed: that would write what is left in it after a failure
		StreamWriter text = new(target, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), BUFFER_SIZE, leaveOpen: true);
		CsvWriter csv = new(text, new CsvWriterOptions
		{
			MaxFieldCount = names.Length,
			MaxFieldLength = MAX_VALUE_LENGTH,
			MaxRowLength = MAX_ROW_LENGTH,
			MaxRowCount = long.MaxValue,
			MaxContentLength = long.MaxValue,
		});

		bool inPieces = ReadsInPieces(reader);
		string?[] fields = new string?[names.Length];
		HashSet<int> verbatim = [];
		long rows = 0;
		try
		{
			await csv.WriteRowAsync(names, cancellationToken).ConfigureAwait(false);
			while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
			{
				rows++;
				verbatim.Clear();
				int length = 0;
				for (int column = 0; column < names.Length; column++)
				{
					Value value = await ReadAsync(reader, inPieces, rows, column, cancellationToken).ConfigureAwait(false);
					length = Add(length, value, rows);
					fields[column] = value.Text;
					if (value.Kind != Kind.Text)
					{
						verbatim.Add(column);
					}
				}

				await csv.WriteRowAsync(fields, verbatim, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (CsvException refused)
		{
			// Quotes and the apostrophe before a formula can take a value or a row past its limit
			throw refused.Reason == CsvError.FieldTooLong
				? new StepFailureException(
					string.Create(CultureInfo.InvariantCulture, $"Row {refused.Row - 1} holds a value of more than {MAX_VALUE_LENGTH} characters as it is written, and Database/Export wrote no file."),
					failureDetails: null)
				: TooLongRow(refused.Row - 1);
		}

		await text.FlushAsync(cancellationToken).ConfigureAwait(false);
		return rows;
	}

	private static async Task<long> WriteJsonLinesAsync(DbDataReader reader, string[] names, Stream target, CancellationToken cancellationToken)
	{
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

		HashSet<string> distinct = new(StringComparer.Ordinal);
		for (int column = 0; column < names.Length; column++)
		{
			if (!distinct.Add(names[column]))
			{
				throw new StepFailureException(
					string.Create(CultureInfo.InvariantCulture, $"Column {column + 1} has the name of an earlier column, which JSON lines cannot hold, and Database/Export wrote no file."),
					failureDetails: null);
			}
		}

		bool inPieces = ReadsInPieces(reader);
		ArrayBufferWriter<byte> line = new();
		Utf8JsonWriter json = new(line, _json);
		await using (json.ConfigureAwait(false))
		{
			long rows = 0;
			while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
			{
				rows++;
				line.ResetWrittenCount();
				json.Reset();
				json.WriteStartObject();
				int length = 0;
				for (int column = 0; column < names.Length; column++)
				{
					Value value = await ReadAsync(reader, inPieces, rows, column, cancellationToken).ConfigureAwait(false);
					length = Add(length, value, rows);
					json.WritePropertyName(names[column]);
					Write(json, value);
				}

				json.WriteEndObject();
				await json.FlushAsync(cancellationToken).ConfigureAwait(false);
				line.Write("\n"u8);
				await target.WriteAsync(line.WrittenMemory, cancellationToken).ConfigureAwait(false);
			}

			return rows;
		}
	}

	private static int Add(int length, Value value, long row)
	{
		length += value.Text?.Length ?? 0;
		return length <= MAX_ROW_LENGTH ? length : throw TooLongRow(row);
	}

	private static StepFailureException TooLongRow(long row)
		=> new(string.Create(CultureInfo.InvariantCulture, $"Row {row} is longer than {MAX_ROW_LENGTH} characters, and Database/Export wrote no file."), failureDetails: null);

	private static StepFailureException TooLongValue(long row, int column)
		=> new(
			string.Create(CultureInfo.InvariantCulture, $"Row {row}, column {column + 1} holds a value of more than {MAX_VALUE_LENGTH} characters as it is written, and Database/Export wrote no file."),
			failureDetails: null);

	private static StepFailureException Unwritable(long row, int column, string reason)
		=> new(
			string.Create(CultureInfo.InvariantCulture, $"Row {row}, column {column + 1} holds a value that cannot be written ({reason}); cast it to text. Database/Export wrote no file."),
			failureDetails: null);

	// Text and binary values are read piece by piece, so that a huge one is given up at the limit. A provider hands out other types whole.
	private static async Task<Value> ReadAsync(DbDataReader reader, bool inPieces, long row, int column, CancellationToken cancellationToken)
	{
		if (await reader.IsDBNullAsync(column, cancellationToken).ConfigureAwait(false))
		{
			return new Value(Kind.Null, null);
		}

		Value value;
		try
		{
			Type? type = inPieces ? reader.GetFieldType(column) : null;
			using TextReader? text = type == typeof(string) ? TextOf(reader, column) : null;
			if (text is not null)
			{
				value = new Value(Kind.Text, await ReadTextAsync(text, cancellationToken).ConfigureAwait(false) ?? throw TooLongValue(row, column));
			}
			else if (type == typeof(string))
			{
				value = new Value(Kind.Text, reader.GetString(column));
			}
			else if (type == typeof(byte[]))
			{
				Stream bytes = reader.GetStream(column);
				await using (bytes.ConfigureAwait(false))
				{
					value = new Value(Kind.Formatted, await ReadBase64Async(bytes, cancellationToken).ConfigureAwait(false) ?? throw TooLongValue(row, column));
				}
			}
			else
			{
				object whole = reader.GetValue(column);

				// Measured before the Base64 is made, which is a third longer
				value = whole is byte[] { Length: > MAX_BINARY_LENGTH } ? throw TooLongValue(row, column) : Format(whole);
			}
		}
		catch (Exception exception) when (exception is InvalidCastException or OverflowException or NotSupportedException or ArgumentException or FormatException)
		{
			// Only the type: the message can hold the value
			throw Unwritable(row, column, exception.GetType().Name);
		}

		return value.Text is { Length: > MAX_VALUE_LENGTH } ? throw TooLongValue(row, column) : value;
	}

	// Null for a type that reads as text and has no text reader, such as an enumeration of PostgreSQL
	private static TextReader? TextOf(DbDataReader reader, int column)
	{
		try
		{
			return reader.GetTextReader(column);
		}
		catch (Exception exception) when (exception is InvalidCastException or NotSupportedException)
		{
			return null;
		}
	}

	// Null when the text is longer than a value may be
	private static async Task<string?> ReadTextAsync(TextReader reader, CancellationToken cancellationToken)
	{
		char[] buffer = ArrayPool<char>.Shared.Rent(BUFFER_SIZE);
		try
		{
			StringBuilder text = new();
			int read;
			while ((read = await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
			{
				if (read > MAX_VALUE_LENGTH - text.Length)
				{
					return null;
				}

				text.Append(buffer, 0, read);
			}

			return text.ToString();
		}
		finally
		{
			ArrayPool<char>.Shared.Return(buffer, clearArray: true);
		}
	}

	// Null when the Base64 is longer than a value may be
	private static async Task<string?> ReadBase64Async(Stream stream, CancellationToken cancellationToken)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(BUFFER_SIZE);
		try
		{
			using MemoryStream bytes = new();
			int read;
			while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
			{
				if (read > MAX_BINARY_LENGTH - bytes.Length)
				{
					return null;
				}

				await bytes.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			}

			return Convert.ToBase64String(bytes.GetBuffer(), 0, (int)bytes.Length);
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
		}
	}

	private static Value Format(object? value) => value switch
	{
		null or DBNull => new Value(Kind.Null, null),
		string typed => new Value(Kind.Text, typed),
		bool typed => new Value(Kind.Json, typed ? "true" : "false"),
		byte or sbyte or short or ushort or int or uint or long or ulong or decimal or BigInteger => new Value(Kind.Json, Invariant((IFormattable)value)),
		double typed => new Value(double.IsFinite(typed) ? Kind.Json : Kind.Formatted, Invariant(typed)),
		float typed => new Value(float.IsFinite(typed) ? Kind.Json : Kind.Formatted, Invariant(typed)),
		DateTime or DateTimeOffset or DateOnly or TimeOnly => new Value(Kind.Formatted, ((IFormattable)value).ToString("O", CultureInfo.InvariantCulture)),
		TimeSpan typed => new Value(Kind.Formatted, typed.ToString("c", CultureInfo.InvariantCulture)),
		Guid typed => new Value(Kind.Formatted, typed.ToString()),
		byte[] typed => new Value(Kind.Formatted, Convert.ToBase64String(typed)),
		BitArray typed => new Value(Kind.Formatted, string.Create(typed.Length, typed, static (chars, bits) =>
		{
			for (int index = 0; index < chars.Length; index++)
			{
				chars[index] = bits[index] ? '1' : '0';
			}
		})),
		Array or IList or IDictionary or JsonElement or JsonDocument or JsonNode => new Value(Kind.Json, ToJson(value)),
		_ => Other(value),
	};

	private static string Invariant(IFormattable value) => value.ToString(format: null, CultureInfo.InvariantCulture);

	// A type without a text of its own would give its name instead of its value
	private static Value Other(object value)
	{
		string? text = Convert.ToString(value, CultureInfo.InvariantCulture);
		return string.Equals(text, value.GetType().ToString(), StringComparison.Ordinal)
			? throw new NotSupportedException()
			: new Value(Kind.Text, text ?? string.Empty);
	}

	private static string ToJson(object value)
	{
		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter json = new(buffer, _json))
		{
			WriteNested(json, value);
		}

		return Encoding.UTF8.GetString(buffer.WrittenSpan);
	}

	// The writer refuses JSON nested more than 1000 deep, which also ends a collection that holds itself
	private static void WriteNested(Utf8JsonWriter json, object? value)
	{
		switch (value)
		{
			case JsonElement element:
				element.WriteTo(json);
				break;
			case JsonDocument document:
				document.RootElement.WriteTo(json);
				break;
			case JsonNode node:
				node.WriteTo(json);
				break;
			case IDictionary members:
				json.WriteStartObject();
				foreach (DictionaryEntry member in members)
				{
					json.WritePropertyName(Convert.ToString(member.Key, CultureInfo.InvariantCulture) ?? string.Empty);
					WriteNested(json, member.Value);
				}

				json.WriteEndObject();
				break;
			case Array { Rank: > 1 } grid:
				WriteDimension(json, grid, new int[grid.Rank], 0);
				break;
			case IList items and not byte[]:
				json.WriteStartArray();
				foreach (object? item in items)
				{
					WriteNested(json, item);
				}

				json.WriteEndArray();
				break;
			default:
				Write(json, Format(value));
				break;
		}
	}

	private static void WriteDimension(Utf8JsonWriter json, Array grid, int[] indices, int dimension)
	{
		json.WriteStartArray();
		for (int index = 0; index < grid.GetLength(dimension); index++)
		{
			indices[dimension] = index;
			if (dimension == grid.Rank - 1)
			{
				WriteNested(json, grid.GetValue(indices));
			}
			else
			{
				WriteDimension(json, grid, indices, dimension + 1);
			}
		}

		json.WriteEndArray();
	}

	private static void Write(Utf8JsonWriter json, Value value)
	{
		switch (value.Kind)
		{
			case Kind.Null:
				json.WriteNullValue();
				break;
			case Kind.Json:
				json.WriteRawValue(value.Text!);
				break;
			default:
				json.WriteStringValue(value.Text);
				break;
		}
	}
}
