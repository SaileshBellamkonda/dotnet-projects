// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.Transform.Internal;

/// <summary>Reads and writes JSON text.</summary>
internal static class JsonText
{
	private const int FLUSH_THRESHOLD = 16_384;
	private const int MAX_DEPTH = 64;

	/// <summary>Reads JSON text that holds no member name twice in one object.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The value, or <see langword="null"/> for the JSON value <c>null</c>.</returns>
	/// <exception cref="StepFailureException">The text is not valid JSON or is nested too deeply.</exception>
	public static JsonNode? Read(string text)
	{
		try
		{
			return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = MAX_DEPTH });
		}
		catch (JsonException exception)
		{
			throw Refusal.Because($"The source is not valid JSON (line {exception.LineNumber + 1}, position {exception.BytePositionInLine + 1}).");
		}
	}

	/// <summary>Copies a value into a document, which an expression can read any number of times.</summary>
	/// <param name="value">The value.</param>
	/// <param name="maxBytes">The largest value as compact JSON in UTF-8 bytes.</param>
	/// <returns>The document, which the caller disposes.</returns>
	/// <exception cref="StepFailureException">The value is larger than <paramref name="maxBytes"/> or nested too deeply.</exception>
	public static JsonDocument ToDocument(JsonNode? value, int maxBytes)
	{
		using MemoryStream buffer = new();
		using CappedStream capped = new(buffer, maxBytes, leaveOpen: true);
		try
		{
			Write(capped, value, indented: false);
			return JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = MAX_DEPTH });
		}
		catch (IOException) when (capped.LimitExceeded)
		{
			throw Refusal.Because($"The input value is larger than {maxBytes} bytes.");
		}
		catch (JsonException)
		{
			throw Refusal.Because("The value is nested too deeply.");
		}
	}

	/// <summary>Writes a value to a stream, handing over what is written as it grows so that a capped stream stops it early.</summary>
	/// <param name="stream">Where to write.</param>
	/// <param name="value">The value.</param>
	/// <param name="indented">Whether the text is indented.</param>
	/// <exception cref="StepFailureException">The value is nested too deeply.</exception>
	public static void Write(Stream stream, JsonNode? value, bool indented)
	{
		// Relaxed escaping keeps text such as accented letters as it is, so the size is the size of the data
		using Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Indented = indented, NewLine = "\n" });
		Write(writer, value, 0);
	}

	private static void Write(Utf8JsonWriter writer, JsonNode? node, int depth)
	{
		if (depth > MAX_DEPTH)
		{
			throw Refusal.Because("The value is nested too deeply.");
		}

		switch (node)
		{
			case JsonObject members:
				writer.WriteStartObject();
				foreach (KeyValuePair<string, JsonNode?> member in members)
				{
					writer.WritePropertyName(member.Key);
					Write(writer, member.Value, depth + 1);
				}

				writer.WriteEndObject();
				break;

			case JsonArray items:
				writer.WriteStartArray();
				foreach (JsonNode? item in items)
				{
					Write(writer, item, depth + 1);
				}

				writer.WriteEndArray();
				break;

			case null:
				writer.WriteNullValue();
				break;

			default:
				node.WriteTo(writer);
				break;
		}

		if (writer.BytesPending > FLUSH_THRESHOLD)
		{
			writer.Flush();
		}
	}
}
