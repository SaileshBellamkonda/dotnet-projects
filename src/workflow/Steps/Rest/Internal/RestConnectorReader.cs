// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Unicode;

using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Turns a document into a checked definition and back.</summary>
internal static partial class RestConnectorReader
{
	internal const int MAX_DOCUMENT_BYTES = WorkflowConnectorLimits.MAX_DOCUMENT_BYTES;

	private const string TOO_LARGE = "it is larger than 1 MiB.";
	private const string NOT_JSON = "it is not a JSON document of the connector format.";

	internal static RestConnectorDefinition Read(Stream stream) => Parse(ReadCapped(stream));

	internal static RestConnectorDefinition Parse(byte[] document)
	{
		if (document.Length > MAX_DOCUMENT_BYTES)
		{
			throw new RestConnectorDefinitionException(null, null, TOO_LARGE);
		}

		ReadOnlySpan<byte> text = document;
		if (text.StartsWith(Encoding.UTF8.Preamble))
		{
			text = text[Encoding.UTF8.Preamble.Length..];
		}

		// The reader decodes a string only when it is read, and the text of a schema is not read here.
		if (!Utf8.IsValid(text))
		{
			throw new RestConnectorDefinitionException(null, null, NOT_JSON);
		}

		try
		{
			RestConnectorDefinition definition = JsonSerializer.Deserialize(text, RestConnectorJsonContext.Default.RestConnectorDefinition)
				?? throw new RestConnectorDefinitionException(null, null, NOT_JSON);
			RestDefinitionRules.Check(definition);

			// Writing decodes every string of the schemas, so that half a surrogate pair fails here and not at a later use.
			_ = Write(definition);
			return definition;
		}
		catch (JsonException ex)
		{
			throw Refused(ex);
		}
		catch (InvalidOperationException)
		{
			// A half of a surrogate pair in an escape. The message could quote the document, so it is not passed on.
			throw new RestConnectorDefinitionException(null, null, NOT_JSON);
		}
	}

	internal static byte[] Write(RestConnectorDefinition definition)
	{
		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
		{
			JsonSerializer.Serialize(writer, definition, RestConnectorJsonContext.Default.RestConnectorDefinition);
		}

		return buffer.WrittenSpan.ToArray();
	}

	internal static byte[] ReadCapped(Stream stream)
	{
		byte[] buffer = new byte[MAX_DOCUMENT_BYTES + 1];
		int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
		return read <= MAX_DOCUMENT_BYTES
			? buffer[..read]
			: throw new RestConnectorDefinitionException(null, null, TOO_LARGE);
	}

	// The serializer's own message can quote the document; only where it happened and the names of our members are kept.
	private static RestConnectorDefinitionException Refused(JsonException exception)
	{
		List<string> path = [.. PathSegment().Matches(exception.Path ?? string.Empty).Select(match => match.Groups[match.Groups[1].Success ? 1 : 2].Value)];
		if (exception.Message.Contains("missing required properties", StringComparison.Ordinal))
		{
			int list = exception.Message.IndexOf("including", StringComparison.Ordinal);
			Match missing = QuotedName().Match(exception.Message, Math.Max(list, 0));
			if (list >= 0 && missing.Success)
			{
				path.Add(missing.Groups[1].Value);
			}
		}

		string? operation = null;
		if (path is ["operations", string name, ..] && RestDefinitionRules.IsName(name, RestDefinitionRules.MAX_OPERATION_NAME))
		{
			operation = name;
			path.RemoveRange(0, 2);
			if (path.Count == 0)
			{
				path.Add("operations");
			}
		}

		string problem = string.Create(CultureInfo.InvariantCulture, $"{NOT_JSON} Line {(exception.LineNumber ?? 0) + 1}, byte {exception.BytePositionInLine ?? 0}.");
		return new RestConnectorDefinitionException(operation, path.Count == 0 ? null : RestDefinitionRules.Capped(string.Join('.', path)), problem);
	}

	[GeneratedRegex(@"\.([^.\[]+)|\['((?:[^']|'(?!\]))*)'\]", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PathSegment();

	[GeneratedRegex("'([A-Za-z]+)'", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex QuotedName();
}
