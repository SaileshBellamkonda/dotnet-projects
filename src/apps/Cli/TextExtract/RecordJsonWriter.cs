// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Json;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Writes the JSON of the application: UTF-8 without a byte-order mark, indented by two spaces, with line feeds and a final one.
/// </summary>
/// <remarks>
/// <para>
/// A cell of a list column is an array of its items. A cell of a typed column is a number for <c>int</c>, <c>uint</c>,
/// <c>bytes</c> and <c>decimal</c>, a Boolean for <c>bool</c> and its canonical text for the other types; an empty cell and a cell
/// whose text did not convert have no key. Every other cell is its text, empty or not. Numbers are written the same way whatever
/// the culture of the process.
/// </para>
/// </remarks>
internal static class RecordJsonWriter
{
	private static readonly JsonWriterOptions _options = new() { Indented = true, NewLine = "\n" };

	/// <summary>
	/// Renders one JSON value.
	/// </summary>
	/// <param name="write">Writes the value to the writer it is given.</param>
	/// <returns>The bytes, ending with a line feed.</returns>
	internal static byte[] Render(Action<Utf8JsonWriter> write)
	{
		ArgumentNullException.ThrowIfNull(write);

		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer, _options))
		{
			write(writer);
		}

		buffer.Write("\n"u8);
		return buffer.WrittenSpan.ToArray();
	}

	/// <summary>
	/// Writes the <c>records</c> array: one object for each record, with the columns in order.
	/// </summary>
	/// <param name="writer">The writer.</param>
	/// <param name="columns">The columns, in the order of the cells of a record.</param>
	/// <param name="records">The records.</param>
	internal static void WriteRecords(Utf8JsonWriter writer, IReadOnlyList<ColumnDefinition> columns, IReadOnlyList<ExtractRecord> records)
	{
		ArgumentNullException.ThrowIfNull(writer);
		ArgumentNullException.ThrowIfNull(columns);
		ArgumentNullException.ThrowIfNull(records);

		writer.WriteStartArray("records");
		foreach (ExtractRecord record in records)
		{
			writer.WriteStartObject();
			for (int i = 0; i < columns.Count; i++)
			{
				WriteCell(writer, columns[i], record[i]);
			}

			writer.WriteEndObject();
		}

		writer.WriteEndArray();
	}

	/// <summary>
	/// Writes the <c>diagnostics</c> array.
	/// </summary>
	/// <param name="writer">The writer.</param>
	/// <param name="diagnostics">The diagnostics, in the order given.</param>
	internal static void WriteDiagnostics(Utf8JsonWriter writer, IEnumerable<Diagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(writer);
		ArgumentNullException.ThrowIfNull(diagnostics);

		writer.WriteStartArray("diagnostics");
		foreach (Diagnostic diagnostic in diagnostics)
		{
			writer.WriteStartObject();
			writer.WriteString("code", diagnostic.Code);
			writer.WriteString("severity", diagnostic.Severity.ToString());
			writer.WriteNumber("line", diagnostic.Line);
			writer.WriteNumber("column", diagnostic.Column);
			writer.WriteString("message", diagnostic.Message);
			if (diagnostic.Source is not null)
			{
				writer.WriteString("source", diagnostic.Source);
			}

			writer.WriteEndObject();
		}

		writer.WriteEndArray();
	}

	/// <summary>
	/// Writes the <c>statistics</c> object.
	/// </summary>
	/// <param name="writer">The writer.</param>
	/// <param name="statistics">The counts of a run.</param>
	internal static void WriteStatistics(Utf8JsonWriter writer, ExtractStatistics statistics)
	{
		ArgumentNullException.ThrowIfNull(writer);

		writer.WriteStartObject("statistics");
		writer.WriteNumber("linesRead", statistics.LinesRead);
		writer.WriteNumber("linesUnmatched", statistics.LinesUnmatched);
		writer.WriteNumber("ruleMatches", statistics.RuleMatches);
		writer.WriteNumber("recordsEmitted", statistics.RecordsEmitted);
		writer.WriteNumber("recordsSuppressed", statistics.RecordsSuppressed);
		writer.WriteEndObject();
	}

	/// <summary>
	/// Writes the <c>trace</c> object, which holds text of the input.
	/// </summary>
	/// <param name="writer">The writer.</param>
	/// <param name="trace">The trace of a run.</param>
	internal static void WriteTrace(Utf8JsonWriter writer, ExtractTrace trace)
	{
		ArgumentNullException.ThrowIfNull(writer);
		ArgumentNullException.ThrowIfNull(trace);

		writer.WriteStartObject("trace");
		writer.WriteBoolean("truncated", trace.IsTruncated);
		writer.WriteStartArray("lines");
		foreach (ExtractTraceLine line in trace.Lines)
		{
			writer.WriteStartObject();
			writer.WriteNumber("line", line.LineNumber);
			writer.WriteString("state", line.State);
			if (line.Source is not null)
			{
				writer.WriteString("source", line.Source);
			}

			writer.WriteStartArray("rules");
			foreach (ExtractTraceRule rule in line.Rules)
			{
				WriteTraceRule(writer, rule);
			}

			writer.WriteEndArray();
			writer.WriteEndObject();
		}

		writer.WriteEndArray();
		writer.WriteEndObject();
	}

	private static void WriteTraceRule(Utf8JsonWriter writer, ExtractTraceRule rule)
	{
		writer.WriteStartObject();
		writer.WriteNumber("ruleLine", rule.RuleLine);
		writer.WriteStartArray("captures");
		foreach (ExtractTraceCapture capture in rule.Captures)
		{
			writer.WriteStartObject();
			writer.WriteString("field", capture.Field);
			writer.WriteString("text", capture.Text);
			writer.WriteEndObject();
		}

		writer.WriteEndArray();
		writer.WriteString("recordAction", rule.RecordAction);
		writer.WriteString("flowAction", rule.FlowAction);
		writer.WriteString("nextState", rule.NextState);
		writer.WriteEndObject();
	}

	private static void WriteCell(Utf8JsonWriter writer, ColumnDefinition column, FieldValue value)
	{
		if (column.IsList)
		{
			writer.WriteStartArray(column.Name);
			foreach (string item in value.Items)
			{
				writer.WriteStringValue(item);
			}

			writer.WriteEndArray();
		}
		else if (column.Type == FieldType.Text)
		{
			writer.WriteString(column.Name, value.Text);
		}
		else if (value.Type != FieldType.Text)
		{
			WriteTyped(writer, column.Name, value);
		}
	}

	private static void WriteTyped(Utf8JsonWriter writer, string name, FieldValue value)
	{
		if (value.TryGetInt64(out long signed))
		{
			writer.WriteNumber(name, signed);
		}
		else if (value.TryGetUInt64(out ulong unsigned))
		{
			writer.WriteNumber(name, unsigned);
		}
		else if (value.TryGetDecimal(out decimal number))
		{
			writer.WriteNumber(name, number);
		}
		else if (value.TryGetBoolean(out bool flag))
		{
			writer.WriteBoolean(name, flag);
		}
		else
		{
			writer.WriteString(name, value.Canonical);
		}
	}
}
