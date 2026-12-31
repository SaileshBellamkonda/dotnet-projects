// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.Unicode;

using GoldBull.Workflow.Store;

using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

/// <summary>Reads a hostile JSON or YAML document into a JSON tree, refusing it at the first breach of a limit.</summary>
/// <remarks>Both forms are read one token at a time and stop there, so no tree of a refused document is built.</remarks>
internal static partial class OpenApiDocumentReader
{
	private const int MAX_BYTES = WorkflowConnectorLimits.MAX_IMPORT_BYTES;
	private const int MAX_DEPTH = 64;
	private const int MAX_VALUES = 200_000;

	private const string TOO_LARGE = "the document is larger than 10 MiB.";
	private const string TOO_DEEP = "the document is nested more than 64 levels deep.";
	private const string TOO_MANY = "the document holds more than 200000 values.";
	private const string ANCHOR = "the document uses a YAML anchor or alias, which the importer refuses.";
	private const string NOT_TEXT = "the document is not UTF-8 text.";
	private const string TWICE = "the document has an object with the same name twice.";

	public static JsonObject Read(Stream document)
	{
		ReadOnlyMemory<byte> text = ReadCapped(document);
		if (text.Span.StartsWith(Encoding.UTF8.Preamble))
		{
			text = text[Encoding.UTF8.Preamble.Length..];
		}

		if (!Utf8.IsValid(text.Span))
		{
			throw new OpenApiRefusedException(NOT_TEXT);
		}

		ReadOnlySpan<byte> start = text.Span.TrimStart(" \t\r\n"u8);
		byte[]? converted = null;
		if (!start.IsEmpty && start[0] == (byte)'{')
		{
			CheckJson(text.Span);
		}
		else
		{
			converted = FromYaml(Encoding.UTF8.GetString(text.Span));
		}

		return JsonNode.Parse(converted ?? text.Span, documentOptions: new JsonDocumentOptions { MaxDepth = MAX_DEPTH }) as JsonObject
			?? throw new OpenApiRefusedException("the document is not an object.");
	}

	private static ReadOnlyMemory<byte> ReadCapped(Stream document)
	{
		MemoryStream bytes = new();
		byte[] buffer = new byte[81920];
		int read;
		while ((read = document.Read(buffer)) > 0)
		{
			if (bytes.Length + read > MAX_BYTES)
			{
				throw new OpenApiRefusedException(TOO_LARGE);
			}

			bytes.Write(buffer, 0, read);
		}

		return bytes.GetBuffer().AsMemory(0, (int)bytes.Length);
	}

	private static void CheckJson(ReadOnlySpan<byte> text)
	{
		// One level more than allowed, so the refusal is this reader's own.
		Utf8JsonReader reader = new(text, new JsonReaderOptions { MaxDepth = MAX_DEPTH + 1 });
		Stack<HashSet<string>> objects = new();
		int values = 0;
		try
		{
			while (reader.Read())
			{
				switch (reader.TokenType)
				{
					case JsonTokenType.StartObject or JsonTokenType.StartArray:
						if (reader.CurrentDepth >= MAX_DEPTH)
						{
							throw new OpenApiRefusedException(TOO_DEEP);
						}

						if (reader.TokenType == JsonTokenType.StartObject)
						{
							objects.Push(new HashSet<string>(StringComparer.Ordinal));
						}

						values++;
						break;
					case JsonTokenType.EndObject:
						_ = objects.Pop();
						break;
					case JsonTokenType.PropertyName:
						// A property name token always has text.
						if (!objects.Peek().Add(reader.GetString()!))
						{
							throw new OpenApiRefusedException(TWICE);
						}

						break;
					case JsonTokenType.EndArray:
						break;
					default:
						if (reader.TokenType == JsonTokenType.String)
						{
							// Half a surrogate pair fails here and not later.
							_ = reader.GetString();
						}

						values++;
						break;
				}

				if (values > MAX_VALUES)
				{
					throw new OpenApiRefusedException(TOO_MANY);
				}
			}
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			throw new OpenApiRefusedException("the document is not JSON.");
		}
	}

	// YAML 1.2 core schema: what a plain scalar means; every other scalar is text.
	private static byte[] FromYaml(string text)
	{
		ArrayBufferWriter<byte> json = new();
		using Utf8JsonWriter writer = new(json);
		Stack<Frame> open = new();
		int values = 0;
		int documents = 0;
		try
		{
			Parser parser = new(new StringReader(text));
			while (parser.MoveNext())
			{
				// Current is set once MoveNext returns true.
				ParsingEvent current = parser.Current!;
				if (current is AnchorAlias or NodeEvent { Anchor.IsEmpty: false })
				{
					throw new OpenApiRefusedException(ANCHOR);
				}

				if (current is DocumentStart && ++documents > 1)
				{
					throw new OpenApiRefusedException("the file holds more than one YAML document.");
				}

				if (current is MappingEnd)
				{
					_ = open.Pop();
					writer.WriteEndObject();
					continue;
				}

				if (current is SequenceEnd)
				{
					_ = open.Pop();
					writer.WriteEndArray();
					continue;
				}

				if (current is not NodeEvent)
				{
					continue;
				}

				if (open.TryPeek(out Frame? frame) && frame.Names is { } names)
				{
					if (frame.ExpectsName)
					{
						if (current is not Scalar name)
						{
							throw new OpenApiRefusedException("a name in the YAML document is not a single value.");
						}

						if (!names.Add(name.Value))
						{
							throw new OpenApiRefusedException(TWICE);
						}

						writer.WritePropertyName(name.Value);
						frame.ExpectsName = false;
						continue;
					}

					frame.ExpectsName = true;
				}

				if (++values > MAX_VALUES)
				{
					throw new OpenApiRefusedException(TOO_MANY);
				}

				if (current is Scalar scalar)
				{
					Write(writer, scalar);
					continue;
				}

				if (open.Count >= MAX_DEPTH)
				{
					throw new OpenApiRefusedException(TOO_DEEP);
				}

				if (current is MappingStart)
				{
					writer.WriteStartObject();
					open.Push(new Frame(new HashSet<string>(StringComparer.Ordinal)));
				}
				else
				{
					writer.WriteStartArray();
					open.Push(new Frame(null));
				}
			}
		}
		catch (Exception exception) when (exception is YamlException or InvalidOperationException or ArgumentException)
		{
			throw new OpenApiRefusedException("the document is neither JSON nor YAML that can be read.");
		}

		writer.Flush();
		return json.WrittenCount > 0 ? json.WrittenSpan.ToArray() : throw new OpenApiRefusedException("the document is empty.");
	}

	private static void Write(Utf8JsonWriter writer, Scalar scalar)
	{
		string value = scalar.Value;
		bool plain = scalar.Style == ScalarStyle.Plain && scalar.Tag.IsEmpty;
		if (plain && value is "" or "~" or "null" or "Null" or "NULL")
		{
			writer.WriteNullValue();
		}
		else if (plain && value is "true" or "True" or "TRUE")
		{
			writer.WriteBooleanValue(true);
		}
		else if (plain && value is "false" or "False" or "FALSE")
		{
			writer.WriteBooleanValue(false);
		}
		else if (plain && JsonNumber().IsMatch(value))
		{
			writer.WriteRawValue(value);
		}
		else
		{
			writer.WriteStringValue(value);
		}
	}

	[GeneratedRegex(@"^-?(?:0|[1-9][0-9]{0,30})(?:\.[0-9]{1,30})?(?:[eE][+-]?[0-9]{1,3})?\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex JsonNumber();

	// An open mapping or sequence; a mapping has the names it has seen.
	private sealed class Frame(HashSet<string>? names)
	{
		public HashSet<string>? Names { get; } = names;

		public bool ExpectsName { get; set; } = names is not null;
	}
}
