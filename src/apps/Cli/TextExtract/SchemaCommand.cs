// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The <c>schema</c> command: prints a JSON Schema (draft 2020-12) of one record that <c>run</c> prints for a template, or for the
/// templates that a catalog selects.
/// </summary>
/// <remarks>
/// <para>
/// A text column and the address, <c>mac</c>, <c>duration</c> and prefix types are strings, <c>int</c> and <c>uint</c> integers
/// (<c>uint</c> not below 0), <c>bytes</c> an integer not below 0, <c>decimal</c> a number, <c>bool</c> a Boolean and a list column an
/// array of strings. The key of a text or list column is required; the key of a typed column is not, because an empty or invalid
/// typed cell has none. No other key is allowed.
/// </para>
/// <para>
/// The diagnostics of reading go to standard error, one line each. The exit code is 1 when reading has an error, and nothing is
/// printed on standard output then.
/// </para>
/// </remarks>
internal static class SchemaCommand
{
	private const string DRAFT = "https://json-schema.org/draft/2020-12/schema";

	/// <summary>
	/// Runs the command.
	/// </summary>
	/// <param name="args">The arguments of the process, the command first; the caller has already checked that the command is <see cref="RunArgumentsParser.SCHEMA_COMMAND"/>.</param>
	/// <param name="standardOutput">The stream that receives the schema.</param>
	/// <param name="standardError">The stream that receives a usage error and the diagnostics of reading.</param>
	/// <param name="cancellationToken">The token that cancels the run; it is observed before the template is read.</param>
	/// <returns>The exit code; see <see cref="ExitCodes"/>.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled; nothing is written then.</exception>
	internal static int Run(IReadOnlyList<string> args, Stream standardOutput, Stream standardError, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(standardOutput);
		ArgumentNullException.ThrowIfNull(standardError);

		if (!RunArgumentsParser.TryParse(args, out RunArguments? arguments, out string? error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		cancellationToken.ThrowIfCancellationRequested();
		if (!TemplateInput.TryLoad(arguments, out TemplateInput? template, out error))
		{
			return ConverterApplication.UsageFailure(standardError, error);
		}

		ConverterApplication.WriteText(standardError, string.Concat(template.Diagnostics.Select(diagnostic => TemplateInput.Line(template.Name, diagnostic))));
		if (template.Extractor is null)
		{
			return ExitCodes.CONVERSION_ERRORS;
		}

		standardOutput.Write(RecordJsonWriter.Render(writer => Write(writer, template.Columns)));
		standardOutput.Flush();
		return ExitCodes.SUCCESS;
	}

	private static void Write(Utf8JsonWriter writer, IReadOnlyList<ColumnDefinition> columns)
	{
		writer.WriteStartObject();
		writer.WriteString("$schema", DRAFT);
		writer.WriteString("type", "object");
		writer.WriteStartObject("properties");
		foreach (ColumnDefinition column in columns)
		{
			WriteProperty(writer, column);
		}

		writer.WriteEndObject();
		writer.WriteStartArray("required");
		foreach (ColumnDefinition column in columns.Where(static column => column.IsList || column.Type == FieldType.Text))
		{
			writer.WriteStringValue(column.Name);
		}

		writer.WriteEndArray();
		writer.WriteBoolean("additionalProperties", false);
		writer.WriteEndObject();
	}

	private static void WriteProperty(Utf8JsonWriter writer, ColumnDefinition column)
	{
		writer.WriteStartObject(column.Name);
		if (column.IsList)
		{
			writer.WriteString("type", "array");
			writer.WriteStartObject("items");
			writer.WriteString("type", "string");
			writer.WriteEndObject();
		}
		else
		{
			string type = column.Type switch
			{
				FieldType.Int or FieldType.UInt or FieldType.Bytes => "integer",
				FieldType.Decimal => "number",
				FieldType.Bool => "boolean",
				_ => "string",
			};
			writer.WriteString("type", type);
			if (column.Type is FieldType.UInt or FieldType.Bytes)
			{
				writer.WriteNumber("minimum", 0);
			}
		}

		writer.WriteEndObject();
	}
}
